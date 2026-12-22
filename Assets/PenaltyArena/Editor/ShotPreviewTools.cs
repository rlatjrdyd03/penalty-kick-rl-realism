using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PenaltyKickRL.Runtime;
using PenaltyKickRL.Preview;

namespace PenaltyKickRL.EditorTools
{
    public static class ShotPreviewTools
    {
        public const string ScenePath="Assets/PenaltyArena/Scenes/AutomaticShotPreview.unity";
        public const string SaveScenePath="Assets/PenaltyArena/Scenes/StationarySavePreview.unity";
        [MenuItem("Penalty/A2/Create Automatic Shot Preview")]
        public static void Create()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(false);
        }
        [MenuItem("Penalty/A2/Create Stationary Save Preview")]
        public static void CreateSave()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(true);
        }
        public static void CreateAll()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(false); Build(true);
        }
        static void Build(bool withKeeper)
        {
            // Start from A1's camera and lighting, but save only to our own scene path.
            EditorSceneManager.OpenScene(ArenaBuilder.ScenePath);
            var props=GameObject.Find("PreviewOnly_NotAgents");
            if(props != null) UnityEngine.Object.DestroyImmediate(props);
            var arena=GameObject.Find("PenaltyArena");
            if(arena == null) throw new InvalidOperationException("A1 arena missing.");
            var anchors=arena.transform.Find("Anchors");
            var ballPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(BallPrefabTools.PrefabPath);
            var ball=(GameObject)PrefabUtility.InstantiatePrefab(ballPrefab);
            var env=new GameObject("PenaltyEnvironment").AddComponent<PenaltyEnv>();
            env.ball=ball.GetComponent<Rigidbody>();
            env.goalCenter=anchors.Find("GoalCenter"); env.ballStart=anchors.Find("BallStart");
            ball.transform.position=env.ballStart.position;
            var launcher=ball.AddComponent<BallLauncher>(); launcher.goalCenter=env.goalCenter;
            var contact=ball.AddComponent<BallContact>(); contact.env=env;
            if(withKeeper)
            {
                // A stationary contact target to verify Save, not a trained goalie or dive implementation.
                var keeper=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                keeper.name="StationaryKeeperContactTarget"; keeper.tag="Keeper";
                keeper.transform.SetParent(arena.transform,false);
                keeper.transform.localPosition=new Vector3(-.2f,.9f,0);
                keeper.transform.localScale=new Vector3(.6f,.9f,.6f);
                keeper.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/PenaltyArena/Materials/Goalie.mat");
            }
            var line=new GameObject("ShotTrajectory").AddComponent<LineRenderer>();
            line.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/PenaltyArena/Materials/White.mat");
            line.startWidth=line.endWidth=.025f; line.useWorldSpace=true; line.positionCount=0;
            var preview=env.gameObject.AddComponent<AutomaticShotPreview>();
            preview.env=env; preview.launcher=launcher; preview.trajectory=line;
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),withKeeper?SaveScenePath:ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("A2_SHOT_PREVIEW_CREATED");
        }
        [MenuItem("Penalty/A2/Open Automatic Shot Preview")]
        public static void Open()
        {
            if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
        [MenuItem("Penalty/A2/Open Stationary Save Preview")]
        public static void OpenSave()
        {
            if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(SaveScenePath);
        }
    }
}
