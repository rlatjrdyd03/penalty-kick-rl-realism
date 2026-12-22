using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using PenaltyKickRL.Preview;
using PenaltyKick.Bots;

namespace PenaltyKickRL.EditorTools
{
    public static class BallPrefabTools
    {
        public const string PrefabPath = "Assets/PenaltyArena/Prefabs/PenaltyBall.prefab";
        public const string ScenePath = "Assets/PenaltyArena/Scenes/BallDropPreview.unity";

        [MenuItem("Penalty/A2/Create Ball Prefab and Drop Preview")]
        public static void Create()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ball = new GameObject("PenaltyBall");
            var collider = ball.AddComponent<SphereCollider>();
            collider.radius = BotSpec.BallRadius;
            var body = ball.AddComponent<Rigidbody>();
            body.mass = .43f;
            body.useGravity = true;
            body.isKinematic = false;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            // Baseline without drag. Agree on air resistance with AutoKicker before adding it.
            body.linearDamping = BotSpec.BallLinearDamping;
            body.angularDamping = 0;
            var visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "BallVisual";
            visual.transform.SetParent(ball.transform, false);
            visual.transform.localScale = Vector3.one * .22f;
            UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/PenaltyArena/Materials/Ball.mat");
            PrefabUtility.SaveAsPrefabAssetAndConnect(ball, PrefabPath, InteractionMode.AutomatedAction);
            ball.transform.position = new Vector3(-11, 2, 0);
            var arena = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaBuilder.PrefabPath);
            if (arena == null) throw new InvalidOperationException("A1 arena prefab missing.");
            PrefabUtility.InstantiatePrefab(arena);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.4f;
            sun.transform.rotation = Quaternion.Euler(50,-30,0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f,.6f,.65f);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(-15,4,-5);
            camera.transform.LookAt(new Vector3(-11,.7f,0));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.10f,.16f,.22f);
            camera.gameObject.AddComponent<AudioListener>();
            camera.gameObject.AddComponent<ArenaFreeCamera>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Validate();
            Debug.Log("A2_BALL_CREATED");
        }

        [MenuItem("Penalty/A2/Open Ball Drop Preview")]
        public static void OpenPreview()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Penalty/A2/Validate Ball Prefab")]
        public static void Validate()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Require(prefab != null, "Ball prefab exists");
            var body = prefab.GetComponent<Rigidbody>();
            var collider = prefab.GetComponent<SphereCollider>();
            Require(body != null && collider != null, "Root Rigidbody and SphereCollider");
            Require(prefab.transform.localScale == Vector3.one, "Root scale is one");
            Near(collider.radius,.11f,"Radius"); Near(body.mass,.43f,"Mass");
            Require(collider.center == Vector3.zero && !collider.isTrigger, "Centred solid collider");
            Require(prefab.GetComponentsInChildren<Collider>().Length == 1, "One collider only");
            Require(body.useGravity && !body.isKinematic, "Dynamic gravity body");
            Require(body.constraints == RigidbodyConstraints.FreezeRotation, "All rotation locked, translation free");
            Require(body.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic, "Continuous dynamic collision");
            Near(body.linearDamping,0,"Baseline drag");
            var visual = prefab.transform.Find("BallVisual");
            Require(visual != null, "Visual child");
            Near(visual.localScale.x,.22f,"Visual diameter");
            Require(visual.GetComponent<Renderer>().sharedMaterial.shader.name.StartsWith("Universal Render Pipeline/"),"URP material");
            if (Application.isPlaying) ValidatePhysics(prefab);
            Directory.CreateDirectory("LocalVerification");
            File.WriteAllText("LocalVerification/A2-ball-validation.txt", "PASS\nUnity: "+Application.unityVersion+"\nRadius .11m, mass .43kg, gravity, rotation lock, CCD, single collider, URP.\nPhysics checked: "+Application.isPlaying+"\n");
            Debug.Log("A2_BALL_VALIDATION_PASS");
        }

        static void ValidatePhysics(GameObject prefab)
        {
            Require(Physics.gravity == new Vector3(0,-9.81f,0),"Team gravity");
            var scene = SceneManager.CreateScene("BallPhysicsValidation",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            try
            {
                var arena = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ArenaBuilder.PrefabPath));
                SceneManager.MoveGameObjectToScene(arena,scene);
                var ball = UnityEngine.Object.Instantiate(prefab);
                SceneManager.MoveGameObjectToScene(ball,scene);
                var body = ball.GetComponent<Rigidbody>();
                var physics = scene.GetPhysicsScene();
                // Repeat identical drops, and check freefall before contact.
                Vector3? previousRest = null;
                for (int trial=0;trial<3;trial++)
                {
                    Reset(body,new Vector3(-11,2,0),Vector3.zero);
                    for(int i=0;i<10;i++) physics.Simulate(.02f);
                    Near(body.position.y,2-.5f*9.81f*.2f*.2f,"Freefall",.03f);
                    for(int i=0;i<100;i++) physics.Simulate(.02f);
                    Near(body.position.y,.11f,"Ground contact",.025f);
                    Require(body.angularVelocity.sqrMagnitude < .0001f,"No spin");
                    if(previousRest.HasValue) Require(Vector3.Distance(previousRest.Value,body.position)<.002f,"Repeat drop stability");
                    previousRest=body.position;
                }
                // Each step travels .54m at 27m/s, greater than a .12m post thickness.
                foreach(float speed in new[]{10f,20f,27f})
                {
                    foreach(float z in new[]{-3.72f,3.72f})
                    {
                        Reset(body,new Vector3(-.5f,1,z),new Vector3(speed,0,0));
                        for(int i=0;i<10;i++) physics.Simulate(.02f);
                        Require(body.position.x < -.05f,"No post tunnelling at "+speed+"m/s, Z="+z);
                        Require(body.linearVelocity.x<1,"Post stops forward motion");
                    }
                }
                Reset(body,new Vector3(-.5f,2.5f,0),new Vector3(27,0,0));
                for(int i=0;i<10;i++) physics.Simulate(.02f);
                Require(body.position.x < -.05f,"No crossbar tunnelling at 27m/s");
                // Open goal mouth must remain traversable.
                Reset(body,new Vector3(-.5f,1,0),new Vector3(27,0,0));
                for(int i=0;i<4;i++) physics.Simulate(.02f);
                Require(body.position.x>1,"Ball passes through open goal mouth");
                // Fast downward motion must also contact the ground.
                Reset(body,new Vector3(-11,.5f,0),new Vector3(0,-27,0));
                for(int i=0;i<20;i++) physics.Simulate(.02f);
                Near(body.position.y,.11f,"Fast ground contact",.025f);
                Debug.Log("A2_BALL_PHYSICS_PASS: freefall, repeat drops, both posts at 10/20/27m/s, crossbar at 27m/s, open mouth, fast ground contact");
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }
        static void Reset(Rigidbody body,Vector3 position,Vector3 velocity)
        {
            body.position=position; body.rotation=Quaternion.identity;
            body.linearVelocity=velocity; body.angularVelocity=Vector3.zero; body.WakeUp();
        }
        static void Near(float actual,float expected,string name,float tolerance=.0001f)
        { Require(Mathf.Abs(actual-expected)<=tolerance,name+": "+actual+" expected "+expected); }
        static void Require(bool condition,string message)
        { if(!condition) throw new InvalidOperationException("A2 ball validation failed: "+message); }
    }
}
