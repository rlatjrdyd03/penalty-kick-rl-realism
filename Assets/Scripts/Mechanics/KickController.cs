using System;
using PenaltyKick.Bots;

namespace PenaltyKick.Mechanics
{
    public enum KickPhase
    {
        Approaching,    // 공에 다가가는 중 (이동 가능)
        Locked,         // 킥 확정: 목표·세기 고정, 발사 대기 (이동 멈춤)
        FireNow,        // 이번 스텝에 공을 발사할 것 (딱 한 번)
        Done,           // 발사 끝
        TimedOut,       // 정해진 시간 안에 킥을 확정하지 못함
    }

    /// <summary>
    /// 킥 규칙 (팀 확정): 슈터가 공 0.3 m 안에 들어온 첫 스텝의 슛목표·세기로 킥을 확정하고,
    /// 0.12초(25 Hz에서 3스텝) 뒤 발사한다. 확정 후 들어오는 행동값은 무시한다.
    /// 에이전트는 결정 스텝마다 Update를 한 번 부르고, FireNow가 나오면 Locked* 값으로 공을 발사한다.
    /// </summary>
    public sealed class KickController
    {
        readonly float reach;               // 킥 확정 거리 (m)
        readonly int fireDelaySteps;        // 확정 후 발사까지 스텝 수
        readonly int maxApproachSteps;      // 이 스텝 안에 확정 못 하면 시간 초과 (0이면 제한 없음)
        int stepsElapsed;                   // 판 시작 후 Update 횟수
        int countdown;                      // 발사까지 남은 스텝

        /// <param name="fireDelaySeconds">확정 후 발사까지 시간 (기본 0.12초 → 3스텝)</param>
        /// <param name="maxApproachSeconds">킥 확정 제한 시간 (기본 1.6초 → 40스텝, 0이면 제한 없음)</param>
        public KickController(float reach = BotSpec.KickReach, float fireDelaySeconds = 0.12f, float maxApproachSeconds = 1.6f)
        {
            if (reach <= 0f) throw new ArgumentOutOfRangeException(nameof(reach), "0보다 커야 합니다.");
            if (fireDelaySeconds < 0f) throw new ArgumentOutOfRangeException(nameof(fireDelaySeconds), "0 이상이어야 합니다.");
            if (maxApproachSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(maxApproachSeconds), "0 이상이어야 합니다.");
            this.reach = reach;
            fireDelaySteps = (int)Math.Round(fireDelaySeconds * BotSpec.DecisionHz);        // 0.12 × 25 = 3
            maxApproachSteps = (int)Math.Round(maxApproachSeconds * BotSpec.DecisionHz);    // 1.6 × 25 = 40
            Reset();
        }

        public KickPhase Phase { get; private set; }
        public int FireDelaySteps => fireDelaySteps;
        public int MaxApproachSteps => maxApproachSteps;

        /// <summary>확정 순간의 행동값 (−1~1). FireNow 때 이 값으로 발사한다.</summary>
        public float LockedAimY { get; private set; }
        public float LockedAimZ { get; private set; }
        public float LockedPower { get; private set; }

        /// <summary>확정 값을 실제 값(m, m/s)으로 바꾼 것. ActionScale과 같은 변환.</summary>
        public float LockedAimHeight => ActionScale.ActToAimHeight(LockedAimY);
        public float LockedAimSide => ActionScale.ActToAimSide(LockedAimZ);
        public float LockedShotSpeed => ActionScale.ActToSpeed(LockedPower);

        /// <summary>슈터가 움직여도 되는지 (확정 전에만 true). 확정 후에는 MoveX·MoveZ를 무시할 것.</summary>
        public bool MovementAllowed => Phase == KickPhase.Approaching;

        /// <summary>판 시작 후 지난 결정 스텝 수.</summary>
        public int StepsElapsed => stepsElapsed;

        /// <summary>판이 시작될 때 부른다.</summary>
        public void Reset()
        {
            Phase = KickPhase.Approaching;
            stepsElapsed = 0;
            countdown = 0;
            LockedAimY = LockedAimZ = LockedPower = 0f;
        }

        /// <summary>
        /// 결정 스텝마다 한 번: 슈터–공 거리와 이번 스텝 행동값(AimY, AimZ, Power)을 넣으면 이번 스텝의 단계를 돌려준다.
        /// </summary>
        public KickPhase Update(float shooterToBall, float aimY, float aimZ, float power)
        {
            stepsElapsed++;
            switch (Phase)
            {
                case KickPhase.Approaching:
                    if (shooterToBall <= reach)
                    {
                        LockedAimY = Clamp(aimY);           // 이 순간의 값으로 확정
                        LockedAimZ = Clamp(aimZ);
                        LockedPower = Clamp(power);
                        countdown = fireDelaySteps;
                        Phase = countdown == 0 ? KickPhase.FireNow : KickPhase.Locked;
                    }
                    else if (maxApproachSteps > 0 && stepsElapsed >= maxApproachSteps)
                    {
                        Phase = KickPhase.TimedOut;         // 1.6초 안에 공에 못 닿음
                    }
                    break;

                case KickPhase.Locked:
                    countdown--;                            // 확정 후 행동값은 무시
                    if (countdown <= 0) Phase = KickPhase.FireNow;
                    break;

                case KickPhase.FireNow:
                    Phase = KickPhase.Done;                 // 발사는 딱 한 스텝만
                    break;
            }
            return Phase;
        }

        static float Clamp(float v) => Math.Max(-1f, Math.Min(1f, v));
    }
}
