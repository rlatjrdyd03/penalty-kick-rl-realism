using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PenaltyKickRL.EditorTools
{
    /// <summary>
    /// 열려 있는 장면의 슈터·키퍼에 블록 인형(보이는 것만)을 붙이거나 뗀다.
    /// 콜라이더는 만들자마자 지우고, 원래 캡슐은 숨기기만 한다(판정 구 Reach·에이전트 설정은 그대로).
    /// </summary>
    public static class BlockBodyTools
    {
        const string BodyName = "BlockBody";
        const float Height = 1.8f;                 // 키 (m)
        const float GoalieCenterHeight = 1.0f;     // 키퍼 루트 = 몸 중심 높이 (판정 구 중심과 같음)

        [MenuItem("Penalty/Body/Create Block Bodies (open scene)")]
        public static void CreateAll()
        {
            int n = 0;
            foreach (var s in Object.FindObjectsByType<ShooterAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { Build(s.transform, BlockBodyAnimator.BodyRole.Shooter, s, null); n++; }
            foreach (var g in Object.FindObjectsByType<GoalieAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { Build(g.transform, BlockBodyAnimator.BodyRole.Goalie, null, g); n++; }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"BLOCK_BODY: {n}명에 블록 인형을 붙였어요. 장면을 저장하세요. (콜라이더 0개, 원래 캡슐은 숨김)");
        }

        [MenuItem("Penalty/Body/Remove Block Bodies (open scene)")]
        public static void RemoveAll()
        {
            int n = 0;
            foreach (var a in Object.FindObjectsByType<BlockBodyAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var r in a.hiddenRenderers.Where(r => r != null)) { Undo.RecordObject(r, "Show original"); r.enabled = true; }
                Undo.DestroyObjectImmediate(a.gameObject);
                n++;
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"BLOCK_BODY: 블록 인형 {n}개를 떼고 원래 캡슐을 다시 보이게 했어요.");
        }

        static void Build(Transform agent, BlockBodyAnimator.BodyRole role, ShooterAgent shooter, GoalieAgent goalie)
        {
            var old = agent.Find(BodyName);
            var restore = old != null ? old.GetComponent<BlockBodyAnimator>()?.hiddenRenderers.ToList() : null;
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            bool isShooter = role == BlockBodyAnimator.BodyRole.Shooter;
            string matName = isShooter ? "Shooter" : "Goalie";
            var team = AssetDatabase.LoadAssetAtPath<Material>($"Assets/PenaltyArena/Materials/{matName}.mat");
            var white = AssetDatabase.LoadAssetAtPath<Material>("Assets/PenaltyArena/Materials/White.mat");

            // 루트: 에이전트 축척을 되돌려 팔다리가 찌그러지지 않게 (슈터 루트는 0.5×0.9×0.5)
            var body = new GameObject(BodyName).transform;
            Undo.RegisterCreatedObjectUndo(body.gameObject, "Create Block Body");
            body.SetParent(agent, false);
            var ls = agent.lossyScale;
            body.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);

            // 발밑을 땅(y=0)에: 슈터 루트 = 발밑, 키퍼 루트 = 몸 중심(1.0 m)
            var fig = Child(body, "Figure", new Vector3(0f, isShooter ? 0f : -GoalieCenterHeight, 0f));
            float k = Height / 1.8f;
            Part(fig, PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.2f * k, 0f), new Vector3(0.36f, 0.35f, 0.24f) * k, team);
            Part(fig, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.68f * k, 0f), Vector3.one * 0.24f * k, white);

            var armL = Limb(fig, k, team, white, "ArmL", new Vector3(-0.24f, 1.47f, 0f), 0.62f, 0.09f, PrimitiveType.Sphere, Vector3.one * 0.1f, Vector3.zero);
            var armR = Limb(fig, k, team, white, "ArmR", new Vector3(0.24f, 1.47f, 0f), 0.62f, 0.09f, PrimitiveType.Sphere, Vector3.one * 0.1f, Vector3.zero);
            var legL = Limb(fig, k, team, white, "LegL", new Vector3(-0.11f, 0.9f, 0f), 0.83f, 0.12f, PrimitiveType.Cube, new Vector3(0.1f, 0.07f, 0.24f), new Vector3(0f, 0f, 0.06f));
            var legR = Limb(fig, k, team, white, "LegR", new Vector3(0.11f, 0.9f, 0f), 0.83f, 0.12f, PrimitiveType.Cube, new Vector3(0.1f, 0.07f, 0.24f), new Vector3(0f, 0f, 0.06f));

            // 원래 보이던 캡슐만 숨김 (판정·물리 콜라이더는 손대지 않음)
            var anim = body.gameObject.AddComponent<BlockBodyAnimator>();
            anim.role = role; anim.shooter = shooter; anim.goalie = goalie;
            anim.armL = armL; anim.armR = armR; anim.legL = legL; anim.legR = legR;
            anim.hiddenRenderers = restore ?? new System.Collections.Generic.List<Renderer>();
            foreach (var r in agent.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(body) || !r.enabled) continue;
                Undo.RecordObject(r, "Hide original");
                r.enabled = false;
                if (!anim.hiddenRenderers.Contains(r)) anim.hiddenRenderers.Add(r);
            }

            anim.ApplyRestPose();   // Play 전에도 키퍼가 슈터 쪽을 보고 대기 자세로 보이게

            int left = body.GetComponentsInChildren<Collider>(true).Length;
            if (left != 0) Debug.LogError($"BLOCK_BODY: {agent.name}의 블록 인형에 콜라이더가 {left}개 남았어요. 지워야 해요.");
        }

        // 팔·다리 하나: 어깨/엉덩이 회전축 → 아래로 기둥 → 끝에 손(구)/발(상자)
        static Transform Limb(Transform fig, float k, Material team, Material white, string name, Vector3 pivot, float length,
                              float thick, PrimitiveType endType, Vector3 endScale, Vector3 endOffset)
        {
            var p = Child(fig, name, pivot * k);
            Part(p, PrimitiveType.Cylinder, name + "Bar", new Vector3(0f, -length / 2f, 0f) * k, new Vector3(thick, length / 2f, thick) * k, team);
            Part(p, endType, name + "End", (new Vector3(0f, -length, 0f) + endOffset) * k, endScale * k, white);
            return p;
        }

        static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static void Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());     // 기본 도형에 자동으로 붙는 콜라이더 제거 (공을 건드리면 안 됨)
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
        }
    }
}
