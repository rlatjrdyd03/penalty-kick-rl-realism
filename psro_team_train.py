"""
PSRO (Policy-Space Response Oracles) Trainer for Team Penalty-Kick-RL (16 Parallel Arenas)
========================================================================================
Runs an explicit game-theoretic PSRO loop over `Builds/TeamPenaltyEnv.exe` (16 parallel arenas):
  1. Maintain policy populations Pi_S (Shooter) and Pi_K (Goalie).
  2. Evaluate empirical payoff matrices M_S, M_K and Goal/Save/Miss/Timeout rates via StatsSideChannel.
  3. Solve Meta-Nash equilibrium (sigma_S, sigma_K) via Projected Replicator Dynamics (PRD).
  4. Train Best-Response (BR) PPO Oracles against the frozen opponent Nash mixture.
  5. Export every iteration's policies to `.pt` and Unity-compatible `.onnx` under `results/<run-id>/`.
"""

from __future__ import annotations
import argparse
import json
import random
import shutil
import time
from pathlib import Path
from typing import Dict, List, Tuple

import numpy as np
import torch
import torch.nn as nn
import torch.optim as optim

from mlagents_envs.environment import UnityEnvironment, ActionTuple
from mlagents_envs.base_env import BehaviorSpec
from mlagents_envs.side_channel.engine_configuration_channel import EngineConfigurationChannel
from mlagents_envs.side_channel.environment_parameters_channel import EnvironmentParametersChannel
from mlagents_envs.side_channel.stats_side_channel import StatsSideChannel
from mlagents.trainers.torch_entities.networks import SimpleActor
from mlagents.trainers.torch_entities.agent_action import AgentAction
from mlagents.trainers.torch_entities.model_serialization import ModelSerializer
from mlagents.trainers.settings import NetworkSettings


ROOT = Path(__file__).resolve().parent
EXE_PATH = ROOT / "Builds" / "TeamPenaltyEnv.exe"
REALISM_EXE_PATH = ROOT / "Builds" / "TeamPenaltyRealismEnv.exe"


class _PolicyExportAdapter:
    def __init__(self, actor: SimpleActor, behavior_spec: BehaviorSpec):
        self.actor = actor
        self.behavior_spec = behavior_spec
        self.export_memory_size = 0


class ValueNet(nn.Module):
    def __init__(self, obs_dim: int, hidden: int = 256):
        super().__init__()
        self.net = nn.Sequential(
            nn.Linear(obs_dim, hidden),
            nn.Tanh(),
            nn.Linear(hidden, hidden),
            nn.Tanh(),
            nn.Linear(hidden, 1),
        )

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        return self.net(x).squeeze(-1)


def make_actor(spec: BehaviorSpec, hidden_units: int = 256, num_layers: int = 2) -> SimpleActor:
    net_settings = NetworkSettings(normalize=True, hidden_units=hidden_units, num_layers=num_layers)
    return SimpleActor(
        observation_specs=spec.observation_specs,
        network_settings=net_settings,
        action_spec=spec.action_spec,
        conditional_sigma=False,
        tanh_squash=False,
    )


def export_actor_onnx(actor: SimpleActor, spec: BehaviorSpec, out_path_no_ext: Path) -> Path:
    out_path_no_ext.parent.mkdir(parents=True, exist_ok=True)
    actor_cpu = actor.eval()
    adapter = _PolicyExportAdapter(actor_cpu, spec)
    serializer = ModelSerializer(adapter)
    serializer.export_policy_model(str(out_path_no_ext))
    return out_path_no_ext.with_suffix(".onnx")


@torch.no_grad()
def infer_action_tuple(actor: SimpleActor, obs_np: np.ndarray) -> ActionTuple:
    obs_list = [torch.from_numpy(obs_np).float()]
    disc_total = sum(actor.action_spec.discrete_branches)
    masks = torch.ones((obs_np.shape[0], disc_total), dtype=torch.bool) if disc_total > 0 else None
    action, _, _ = actor.get_action_and_stats(obs_list, masks=masks)
    return action.to_action_tuple(clip=actor.action_model.clip_action)


def solve_rm_plus_nash(
    payoff_row: np.ndarray,
    payoff_col: np.ndarray,
    iters: int = 20000,
    burn_in: int = 2000,
) -> Tuple[np.ndarray, np.ndarray]:
    """Regret Matching+ (Tammelin, 2014) time-averaged Nash solver for 2-player zero-sum meta-games."""
    m, n = payoff_row.shape
    p = np.ones(m, dtype=np.float64) / m
    q = np.ones(n, dtype=np.float64) / n
    if m == 1 and n == 1:
        return p, q

    reg_p = np.zeros(m, dtype=np.float64)
    reg_q = np.zeros(n, dtype=np.float64)
    sum_p = np.zeros(m, dtype=np.float64)
    sum_q = np.zeros(n, dtype=np.float64)

    for t in range(1, iters + 1):
        u_p = payoff_row @ q
        u_q = p @ payoff_col
        reg_p = np.maximum(0.0, reg_p + (u_p - float(p @ u_p)))
        reg_q = np.maximum(0.0, reg_q + (u_q - float(q @ u_q)))
        sp = reg_p.sum()
        sq = reg_q.sum()
        p = reg_p / sp if sp > 1e-12 else np.ones(m, dtype=np.float64) / m
        q = reg_q / sq if sq > 1e-12 else np.ones(n, dtype=np.float64) / n
        if t > burn_in:
            sum_p += p
            sum_q += q

    return sum_p / sum_p.sum(), sum_q / sum_q.sum()


def evaluate_matchup(
    env: UnityEnvironment,
    stats_ch: StatsSideChannel,
    s_bname: str,
    k_bname: str,
    s_actor: SimpleActor,
    k_actor: SimpleActor,
    target_episodes: int = 160,
) -> Dict[str, float]:
    env.reset()
    stats_ch.get_and_reset_stats()

    s_rew_sum = 0.0
    k_rew_sum = 0.0
    s_ep_acc: Dict[int, float] = {}
    k_ep_acc: Dict[int, float] = {}
    s_done_cnt = 0
    goals = saves = misses = timeouts = 0

    for _ in range(25000):
        s_dec, s_term = env.get_steps(s_bname)
        k_dec, k_term = env.get_steps(k_bname)

        for aid, r in zip(s_dec.agent_id, s_dec.reward):
            s_ep_acc[int(aid)] = s_ep_acc.get(int(aid), 0.0) + float(r)
        for aid, r in zip(k_dec.agent_id, k_dec.reward):
            k_ep_acc[int(aid)] = k_ep_acc.get(int(aid), 0.0) + float(r)

        for aid, r in zip(s_term.agent_id, s_term.reward):
            s_rew_sum += s_ep_acc.pop(int(aid), 0.0) + float(r)
            s_done_cnt += 1
        for aid, r in zip(k_term.agent_id, k_term.reward):
            k_rew_sum += k_ep_acc.pop(int(aid), 0.0) + float(r)

        st = stats_ch.get_and_reset_stats()
        goals += sum(int(round(v)) for v, _ in st.get("Outcome/Goal", []))
        saves += sum(int(round(v)) for v, _ in st.get("Outcome/Save", []))
        misses += sum(int(round(v)) for v, _ in st.get("Outcome/Miss", []))
        timeouts += sum(int(round(v)) for v, _ in st.get("Outcome/Timeout", []))

        if s_done_cnt >= target_episodes:
            break

        if len(s_dec) > 0:
            env.set_actions(s_bname, infer_action_tuple(s_actor, s_dec.obs[0]))
        if len(k_dec) > 0:
            env.set_actions(k_bname, infer_action_tuple(k_actor, k_dec.obs[0]))
        env.step()

    total_eps = max(1, s_done_cnt)
    outcome_total = max(1, goals + saves + misses + timeouts)
    return {
        "episodes": total_eps,
        "goal_rate": goals / outcome_total,
        "save_rate": saves / outcome_total,
        "miss_rate": (misses + timeouts) / outcome_total,
        "timeout_rate": timeouts / outcome_total,
        "shooter_payoff": s_rew_sum / total_eps,
        "keeper_payoff": k_rew_sum / total_eps,
    }


def train_best_response_ppo(
    env: UnityEnvironment,
    stats_ch: StatsSideChannel,
    train_bname: str,
    opp_bname: str,
    train_spec: BehaviorSpec,
    opp_pool: List[SimpleActor],
    opp_probs: np.ndarray,
    init_actor: SimpleActor,
    total_steps: int,
    seed: int,
    buffer_size: int = 4096,
    batch_size: int = 512,
    epochs: int = 4,
    lr: float = 3e-4,
    gamma: float = 0.99,
    gae_lambda: float = 0.95,
    clip_eps: float = 0.2,
    entropy_coef: float = 0.005,
    vf_coef: float = 0.5,
) -> Tuple[SimpleActor, Dict[str, float]]:
    rng = np.random.default_rng(seed)
    obs_dim = train_spec.observation_specs[0].shape[0]
    disc_total = sum(train_spec.action_spec.discrete_branches)

    actor = make_actor(train_spec)
    actor.load_state_dict(init_actor.state_dict())
    actor.train()
    critic = ValueNet(obs_dim, hidden=256)
    optimizer = optim.Adam(list(actor.parameters()) + list(critic.parameters()), lr=lr)

    env.reset()
    stats_ch.get_and_reset_stats()

    arena_opp_idx: Dict[int, int] = {}
    active_traj: Dict[int, List[dict]] = {}
    finished_trajs: List[List[dict]] = []

    collected_total = 0
    buffer_steps = 0
    ep_rewards: List[float] = []
    ep_acc: Dict[int, float] = {}

    obs_proc = actor.network_body.observation_encoder.processors[0]

    def sample_opp() -> int:
        return int(rng.choice(len(opp_pool), p=opp_probs))

    def normalize_for_critic(obs_t: torch.Tensor) -> torch.Tensor:
        with torch.no_grad():
            return obs_proc(obs_t)

    while collected_total < total_steps:
        tr_dec, tr_term = env.get_steps(train_bname)
        op_dec, op_term = env.get_steps(opp_bname)
        stats_ch.get_and_reset_stats()

        for aid in op_term.agent_id:
            arena_opp_idx[int(aid)] = sample_opp()

        for aid, r in zip(tr_dec.agent_id, tr_dec.reward):
            iaid = int(aid)
            ep_acc[iaid] = ep_acc.get(iaid, 0.0) + float(r)
            if iaid in active_traj and len(active_traj[iaid]) > 0:
                active_traj[iaid][-1]["reward"] += float(r)

        for aid, r in zip(tr_term.agent_id, tr_term.reward):
            iaid = int(aid)
            ep_rew = ep_acc.pop(iaid, 0.0) + float(r)
            ep_rewards.append(ep_rew)
            if iaid in active_traj and len(active_traj[iaid]) > 0:
                active_traj[iaid][-1]["reward"] += float(r)
                active_traj[iaid][-1]["done"] = True
                finished_trajs.append(active_traj.pop(iaid))

        if len(op_dec) > 0:
            op_obs = op_dec.obs[0]
            op_aids = op_dec.agent_id
            op_disc_branches = opp_pool[0].action_spec.discrete_branches
            cont_out = np.zeros((len(op_aids), opp_pool[0].action_spec.continuous_size), dtype=np.float32)
            disc_out = np.zeros((len(op_aids), len(op_disc_branches)), dtype=np.int32)

            grouped: Dict[int, List[int]] = {}
            for row_i, aid in enumerate(op_aids):
                iaid = int(aid)
                if iaid not in arena_opp_idx:
                    arena_opp_idx[iaid] = sample_opp()
                grouped.setdefault(arena_opp_idx[iaid], []).append(row_i)

            for opp_i, row_idxs in grouped.items():
                tup = infer_action_tuple(opp_pool[opp_i], op_obs[row_idxs])
                if cont_out.shape[1] > 0:
                    cont_out[row_idxs] = tup.continuous
                if disc_out.shape[1] > 0:
                    disc_out[row_idxs] = tup.discrete
            env.set_actions(opp_bname, ActionTuple(continuous=cont_out, discrete=disc_out))

        if len(tr_dec) > 0:
            obs_np = tr_dec.obs[0]
            obs_t = torch.from_numpy(obs_np).float()
            obs_proc.update_normalization(obs_t)
            masks = torch.ones((obs_np.shape[0], disc_total), dtype=torch.bool) if disc_total > 0 else None

            with torch.no_grad():
                act, stats, _ = actor.get_action_and_stats([obs_t], masks=masks)
                vals = critic(normalize_for_critic(obs_t))
                joint_lp = stats["log_probs"].flatten().view(obs_np.shape[0], -1).sum(dim=-1)

            env.set_actions(train_bname, stats["env_action"])

            cont_np = act.continuous_tensor.cpu().numpy()
            disc_list_np = [d.cpu().numpy() for d in (act.discrete_list or [])]
            lp_np = joint_lp.cpu().numpy()
            val_np = vals.cpu().numpy()

            for i, aid in enumerate(tr_dec.agent_id):
                iaid = int(aid)
                active_traj.setdefault(iaid, []).append({
                    "obs": obs_np[i].copy(),
                    "cont": cont_np[i].copy(),
                    "disc": [d[i].copy() for d in disc_list_np],
                    "logp": float(lp_np[i]),
                    "val": float(val_np[i]),
                    "reward": 0.0,
                    "done": False,
                })
                collected_total += 1
                buffer_steps += 1

        env.step()

        if buffer_steps >= buffer_size:
            all_seqs = list(finished_trajs)
            finished_trajs.clear()
            for iaid, seq in list(active_traj.items()):
                if len(seq) > 0:
                    all_seqs.append(seq)
                active_traj[iaid] = []

            obs_b, cont_b, disc_b, old_lp_b, adv_b, ret_b = [], [], [], [], [], []
            for seq in all_seqs:
                if not seq:
                    continue
                if seq[-1]["done"]:
                    next_val = 0.0
                else:
                    with torch.no_grad():
                        last_o = torch.from_numpy(seq[-1]["obs"]).float().unsqueeze(0)
                        next_val = float(critic(normalize_for_critic(last_o)).item())

                gae = 0.0
                seq_adv = [0.0] * len(seq)
                seq_ret = [0.0] * len(seq)
                for t in reversed(range(len(seq))):
                    nv = next_val if t == len(seq) - 1 else seq[t + 1]["val"]
                    mask = 0.0 if seq[t]["done"] else 1.0
                    delta = seq[t]["reward"] + gamma * nv * mask - seq[t]["val"]
                    gae = delta + gamma * gae_lambda * mask * gae
                    seq_adv[t] = gae
                    seq_ret[t] = gae + seq[t]["val"]

                for t, tr in enumerate(seq):
                    obs_b.append(tr["obs"])
                    cont_b.append(tr["cont"])
                    disc_b.append(tr["disc"])
                    old_lp_b.append(tr["logp"])
                    adv_b.append(seq_adv[t])
                    ret_b.append(seq_ret[t])

            n_samples = len(obs_b)
            if n_samples >= batch_size:
                obs_t = torch.from_numpy(np.asarray(obs_b, dtype=np.float32))
                cont_t = torch.from_numpy(np.asarray(cont_b, dtype=np.float32))
                num_branches = len(train_spec.action_spec.discrete_branches)
                disc_t_list = [
                    torch.from_numpy(np.asarray([d[b_idx] for d in disc_b], dtype=np.int64))
                    for b_idx in range(num_branches)
                ]
                old_lp_t = torch.from_numpy(np.asarray(old_lp_b, dtype=np.float32))
                adv_t = torch.from_numpy(np.asarray(adv_b, dtype=np.float32))
                ret_t = torch.from_numpy(np.asarray(ret_b, dtype=np.float32))
                adv_t = (adv_t - adv_t.mean()) / (adv_t.std() + 1e-8)

                for _ in range(epochs):
                    perm = torch.randperm(n_samples)
                    for start in range(0, n_samples, batch_size):
                        idx = perm[start:start + batch_size]
                        if len(idx) < 8:
                            continue
                        b_obs = obs_t[idx]
                        b_act = AgentAction(
                            continuous_tensor=cont_t[idx],
                            discrete_list=[d[idx] for d in disc_t_list] if num_branches > 0 else None,
                        )
                        b_masks = torch.ones((len(idx), disc_total), dtype=torch.bool) if disc_total > 0 else None
                        stats = actor.get_stats([b_obs], b_act, masks=b_masks)
                        new_lp = stats["log_probs"].flatten().view(len(idx), -1).sum(dim=-1)
                        ent = stats["entropy"].mean()

                        ratio = torch.exp(new_lp - old_lp_t[idx])
                        surr1 = ratio * adv_t[idx]
                        surr2 = torch.clamp(ratio, 1.0 - clip_eps, 1.0 + clip_eps) * adv_t[idx]
                        policy_loss = -torch.min(surr1, surr2).mean()

                        v_pred = critic(normalize_for_critic(b_obs))
                        value_loss = 0.5 * ((v_pred - ret_t[idx]) ** 2).mean()

                        loss = policy_loss + vf_coef * value_loss - entropy_coef * ent
                        optimizer.zero_grad()
                        loss.backward()
                        nn.utils.clip_grad_norm_(list(actor.parameters()) + list(critic.parameters()), 0.5)
                        optimizer.step()

            buffer_steps = 0

    actor.eval()
    return actor, {
        "steps_collected": collected_total,
        "episodes_finished": len(ep_rewards),
        "mean_ep_reward": round(float(np.mean(ep_rewards)), 4) if ep_rewards else 0.0,
    }


def main():
    parser = argparse.ArgumentParser(description="PSRO Trainer for Team Penalty-Kick-RL (16 arenas)")
    parser.add_argument("--run-id", default="PSRO_team_v1")
    parser.add_argument("--iterations", type=int, default=6)
    parser.add_argument("--oracle-steps", type=int, default=200000)
    parser.add_argument("--keeper-oracle-steps", type=int, default=0, help="Keeper BR steps per iter (0 = same as --oracle-steps)")
    parser.add_argument("--eval-episodes", type=int, default=200)
    parser.add_argument("--approach-reward", type=float, default=0.1)
    parser.add_argument("--reserved-dive", type=float, default=1.0)
    parser.add_argument("--realism", action="store_true", help="Enable realism_env=1 (1:1 swept mesh, 3D Magnus, hybrid goalie, independent feint)")
    parser.add_argument("--seed", type=int, default=20261222)
    parser.add_argument("--lr", type=float, default=3e-4)
    parser.add_argument("--entropy-coef", type=float, default=0.005)
    args = parser.parse_args()

    torch.manual_seed(args.seed)
    np.random.seed(args.seed)
    random.seed(args.seed)

    out_dir = ROOT / "results" / args.run_id
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "pool").mkdir(exist_ok=True)

    eng_ch = EngineConfigurationChannel()
    env_ch = EnvironmentParametersChannel()
    stats_ch = StatsSideChannel()
    env_ch.set_float_parameter("approach_reward", args.approach_reward)
    env_ch.set_float_parameter("reserved_dive", args.reserved_dive)
    env_ch.set_float_parameter("realism_env", 1.0 if args.realism else 0.0)
    env_ch.set_float_parameter("bot_progress", 0.0)

    exe = REALISM_EXE_PATH if args.realism else EXE_PATH
    env = UnityEnvironment(
        file_name=str(exe),
        no_graphics=True,
        side_channels=[eng_ch, env_ch, stats_ch],
        base_port=random.randint(5200, 5900),
    )
    eng_ch.set_configuration_parameters(time_scale=20.0, width=320, height=240, quality_level=0)
    env.reset()

    b_names = list(env.behavior_specs.keys())
    s_bname = [b for b in b_names if "Shooter" in b][0]
    k_bname = [b for b in b_names if "Goalie" in b][0]
    s_spec = env.behavior_specs[s_bname]
    k_spec = env.behavior_specs[k_bname]

    s_actor0 = make_actor(s_spec)
    k_actor0 = make_actor(k_spec)
    shooter_pool: List[SimpleActor] = [s_actor0]
    keeper_pool: List[SimpleActor] = [k_actor0]

    torch.save({"Policy": s_actor0.state_dict()}, out_dir / "pool" / "Shooter_iter0.pt")
    torch.save({"Policy": k_actor0.state_dict()}, out_dir / "pool" / "Goalie_iter0.pt")
    export_actor_onnx(s_actor0, s_spec, out_dir / "pool" / "Shooter_iter0")
    export_actor_onnx(k_actor0, k_spec, out_dir / "pool" / "Goalie_iter0")

    cache: Dict[Tuple[int, int], Dict[str, float]] = {}
    history = []

    try:
        for it in range(args.iterations + 1):
            t_it = time.time()
            m, n = len(shooter_pool), len(keeper_pool)
            M_s = np.zeros((m, n), dtype=np.float64)
            M_k = np.zeros((m, n), dtype=np.float64)
            G_mat = np.zeros((m, n), dtype=np.float64)
            S_mat = np.zeros((m, n), dtype=np.float64)
            M_mat = np.zeros((m, n), dtype=np.float64)

            for i in range(m):
                for j in range(n):
                    if (i, j) not in cache:
                        cache[(i, j)] = evaluate_matchup(
                            env, stats_ch, s_bname, k_bname, shooter_pool[i], keeper_pool[j],
                            target_episodes=args.eval_episodes,
                        )
                    c = cache[(i, j)]
                    # Use pure zero-sum match outcome (2*goal_rate - 1) for meta-Nash so shaping reward cannot bias equilibrium
                    M_s[i, j] = 2.0 * c["goal_rate"] - 1.0
                    M_k[i, j] = -M_s[i, j]
                    G_mat[i, j] = c["goal_rate"]
                    S_mat[i, j] = c["save_rate"]
                    M_mat[i, j] = c["miss_rate"]

            sigma_s, sigma_k = solve_rm_plus_nash(M_s, M_k)
            nash_val_s = float(sigma_s @ M_s @ sigma_k)
            nash_val_k = float(sigma_s @ M_k @ sigma_k)
            nash_goal = float(sigma_s @ G_mat @ sigma_k)
            nash_save = float(sigma_s @ S_mat @ sigma_k)
            nash_miss = float(sigma_s @ M_mat @ sigma_k)
            exploit_s = float(np.max(M_s @ sigma_k) - nash_val_s)
            exploit_k = float(np.max(sigma_s @ M_k) - nash_val_k)
            nash_conv = exploit_s + exploit_k

            iter_rec = {
                "iteration": it,
                "pool_size": [m, n],
                "sigma_shooter": [round(float(x), 4) for x in sigma_s],
                "sigma_keeper": [round(float(x), 4) for x in sigma_k],
                "nash_goal_rate": round(nash_goal, 4),
                "nash_save_rate": round(nash_save, 4),
                "nash_miss_rate": round(nash_miss, 4),
                "nash_payoff_shooter": round(nash_val_s, 4),
                "nash_payoff_keeper": round(nash_val_k, 4),
                "nash_conv_in_pool": round(nash_conv, 4),
                "goal_matrix": np.round(G_mat, 4).tolist(),
                "save_matrix": np.round(S_mat, 4).tolist(),
                "miss_matrix": np.round(M_mat, 4).tolist(),
            }
            print(
                f"\n[PSRO Iter {it}] Pool=({m}x{n}) | Nash Goal={nash_goal*100:.1f}% Save={nash_save*100:.1f}% Miss={nash_miss*100:.1f}% "
                f"| sigma_S={iter_rec['sigma_shooter']} | sigma_K={iter_rec['sigma_keeper']}",
                flush=True,
            )

            if it == args.iterations:
                history.append(iter_rec)
                break

            best_s_idx = int(np.argmax(sigma_s))
            best_k_idx = int(np.argmax(sigma_k))

            print(f"  -> Training BR Shooter_{it+1} ({args.oracle_steps} steps) vs Goalie mixture {iter_rec['sigma_keeper']}...", flush=True)
            br_shooter, s_train_stats = train_best_response_ppo(
                env, stats_ch, s_bname, k_bname, s_spec, keeper_pool, sigma_k,
                shooter_pool[best_s_idx], total_steps=args.oracle_steps, seed=args.seed + it * 100 + 1,
                lr=args.lr, entropy_coef=args.entropy_coef,
            )

            k_steps = args.keeper_oracle_steps if args.keeper_oracle_steps > 0 else args.oracle_steps
            print(f"  -> Training BR Goalie_{it+1} ({k_steps} steps) vs Shooter mixture {iter_rec['sigma_shooter']}...", flush=True)
            br_keeper, k_train_stats = train_best_response_ppo(
                env, stats_ch, k_bname, s_bname, k_spec, shooter_pool, sigma_s,
                keeper_pool[best_k_idx], total_steps=k_steps, seed=args.seed + it * 100 + 2,
                lr=args.lr, entropy_coef=args.entropy_coef,
            )

            shooter_pool.append(br_shooter)
            keeper_pool.append(br_keeper)
            torch.save({"Policy": br_shooter.state_dict()}, out_dir / "pool" / f"Shooter_iter{it+1}.pt")
            torch.save({"Policy": br_keeper.state_dict()}, out_dir / "pool" / f"Goalie_iter{it+1}.pt")
            export_actor_onnx(br_shooter, s_spec, out_dir / "pool" / f"Shooter_iter{it+1}")
            export_actor_onnx(br_keeper, k_spec, out_dir / "pool" / f"Goalie_iter{it+1}")

            iter_rec["br_shooter_stats"] = s_train_stats
            iter_rec["br_keeper_stats"] = k_train_stats
            iter_rec["iter_elapsed_s"] = round(time.time() - t_it, 1)
            history.append(iter_rec)

            (out_dir / "psro_summary.json").write_text(
                json.dumps({"args": vars(args), "history": history}, indent=2, ensure_ascii=False),
                encoding="utf-8",
            )

        (out_dir / "psro_summary.json").write_text(
            json.dumps({"args": vars(args), "history": history}, indent=2, ensure_ascii=False),
            encoding="utf-8",
        )
        final_s = int(np.argmax(history[-1]["sigma_shooter"]))
        final_k = int(np.argmax(history[-1]["sigma_keeper"]))
        shutil.copy2(out_dir / "pool" / f"Shooter_iter{final_s}.onnx", out_dir / "PSRO_NashTop_Shooter.onnx")
        shutil.copy2(out_dir / "pool" / f"Goalie_iter{final_k}.onnx", out_dir / "PSRO_NashTop_Keeper.onnx")
        print(f"\n[PSRO Complete] Summary -> {out_dir / 'psro_summary.json'}", flush=True)
        print(f"  Top Nash Shooter: iter{final_s} (weight {history[-1]['sigma_shooter'][final_s]})", flush=True)
        print(f"  Top Nash Keeper : iter{final_k} (weight {history[-1]['sigma_keeper'][final_k]})", flush=True)

    finally:
        env.close()


if __name__ == "__main__":
    main()
