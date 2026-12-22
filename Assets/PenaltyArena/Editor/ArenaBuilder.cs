using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PenaltyKickRL.Preview;

namespace PenaltyKickRL.EditorTools
{
    public static class ArenaBuilder
    {
        public const string Root = "Assets/PenaltyArena";
        public const string PrefabPath = Root + "/Prefabs/PenaltyArena.prefab";
        public const string ScenePath = Root + "/Scenes/ArenaPreview.unity";

        [MenuItem("Penalty/A1/Open Arena Preview")]
        public static void OpenPreview()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Penalty/A1/Create Arena Preview")]
        public static void CreatePreview()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var folder in new[] {"Materials", "Prefabs", "Scenes"})
                Directory.CreateDirectory(Root + "/" + folder);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var grass = Material("Grass", new Color(.055f, .26f, .10f), false);
            var stripe = Material("GrassStripe", new Color(.07f, .30f, .12f), false);
            var white = Material("White", Color.white, true);
            var net = Material("Net", new Color(.65f, .72f, .77f), true);
            var arena = new GameObject("PenaltyArena").transform;
            var field = Child(arena, "Field");
            Box(field, "Ground", new Vector3(-7, -.15f, 0), new Vector3(30, .3f, 46), grass);
            for (int i = 0; i < 10; i++)
                Box(field, "GrassStripe_" + i, new Vector3(-20.5f + 3 * i, .001f, 0),
                    new Vector3(3, .002f, 46), i % 2 == 0 ? stripe : grass, false);
            var markings = Child(arena, "Markings");
            Line(markings, "GoalLine", new Vector3(0,.012f,-22.5f), new Vector3(0,.012f,22.5f), .07f, white);
            Rectangle(markings, "PenaltyArea", -16.5f, 0, 20.16f, white);
            Rectangle(markings, "GoalArea", -5.5f, 0, 9.16f, white);
            var spot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spot.name = "PenaltySpotMark"; spot.transform.SetParent(markings, false);
            spot.transform.localPosition = new Vector3(-11,.015f,0);
            spot.transform.localScale = new Vector3(.22f,.004f,.22f);
            spot.GetComponent<Renderer>().sharedMaterial = white;
            UnityEngine.Object.DestroyImmediate(spot.GetComponent<Collider>());
            float angleLimit = Mathf.Acos(5.5f / 9.15f);
            for (int i = 0; i < 48; i++)
            {
                float a = Mathf.Lerp(-angleLimit, angleLimit, i / 48f);
                float b = Mathf.Lerp(-angleLimit, angleLimit, (i + 1) / 48f);
                Line(markings, "PenaltyArc_" + i,
                    new Vector3(-11-9.15f*Mathf.Cos(a),.014f,9.15f*Mathf.Sin(a)),
                    new Vector3(-11-9.15f*Mathf.Cos(b),.014f,9.15f*Mathf.Sin(b)), .06f, white);
            }
            var goal = Child(arena, "GoalFrame");
            Box(goal, "LeftPost", new Vector3(0,1.22f,-3.72f), new Vector3(.12f,2.44f,.12f), white);
            Box(goal, "RightPost", new Vector3(0,1.22f,3.72f), new Vector3(.12f,2.44f,.12f), white);
            Box(goal, "Crossbar", new Vector3(0,2.50f,0), new Vector3(.12f,.12f,7.56f), white);
            var mesh = Child(arena, "VisualNet_NoColliders");
            for (int i = 0; i <= 30; i++)
            {
                float z = Mathf.Lerp(-3.66f,3.66f,i/30f);
                Line(mesh,"BackVertical_"+i,new Vector3(2,0,z),new Vector3(2,2.44f,z),.012f,net);
                Line(mesh,"RoofLong_"+i,new Vector3(0,2.44f,z),new Vector3(2,2.44f,z),.012f,net);
            }
            for (int j = 0; j <= 10; j++)
            {
                float y = 2.44f*j/10;
                Line(mesh,"BackHorizontal_"+j,new Vector3(2,y,-3.66f),new Vector3(2,y,3.66f),.012f,net);
                Line(mesh,"LeftHorizontal_"+j,new Vector3(0,y,-3.66f),new Vector3(2,y,-3.66f),.012f,net);
                Line(mesh,"RightHorizontal_"+j,new Vector3(0,y,3.66f),new Vector3(2,y,3.66f),.012f,net);
            }
            for (int i = 0; i <= 8; i++)
            {
                float x = 2f*i/8;
                Line(mesh,"RoofCross_"+i,new Vector3(x,2.44f,-3.66f),new Vector3(x,2.44f,3.66f),.012f,net);
                Line(mesh,"LeftVertical_"+i,new Vector3(x,0,-3.66f),new Vector3(x,2.44f,-3.66f),.012f,net);
                Line(mesh,"RightVertical_"+i,new Vector3(x,0,3.66f),new Vector3(x,2.44f,3.66f),.012f,net);
            }
            var anchors = Child(arena,"Anchors");
            Anchor(anchors,"GoalCenter",Vector3.zero);
            Anchor(anchors,"BallStart",new Vector3(-11,.11f,0));
            Anchor(anchors,"ShooterStart",new Vector3(-14,0,0));
            Anchor(anchors,"GoalieStart",new Vector3(-.2f,0,0));
            PrefabUtility.SaveAsPrefabAssetAndConnect(arena.gameObject, PrefabPath, InteractionMode.AutomatedAction);

            // All moving objects are outside the reusable arena prefab.
            var props = new GameObject("PreviewOnly_NotAgents").transform;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name="PreviewBall"; ball.transform.SetParent(props,false);
            ball.transform.localPosition=new Vector3(-11,.11f,0); ball.transform.localScale=Vector3.one*.22f;
            ball.GetComponent<Renderer>().sharedMaterial=Material("Ball",new Color(.96f,.92f,.80f),false);
            var body=ball.AddComponent<Rigidbody>(); body.mass=.43f;
            body.constraints=RigidbodyConstraints.FreezeRotation;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            Player(props,"ShooterPlaceholder",new Vector3(-14,.9f,0),Material("Shooter",new Color(.06f,.3f,.95f),false));
            Player(props,"GoaliePlaceholder",new Vector3(-.2f,.9f,0),Material("Goalie",new Color(.95f,.12f,.05f),false));
            var sun=new GameObject("Sun").AddComponent<Light>(); sun.type=LightType.Directional;
            sun.intensity=1.4f; sun.transform.rotation=Quaternion.Euler(50,-30,0);
            RenderSettings.sun=sun; RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.55f,.6f,.65f);
            var camera=new GameObject("Main Camera").AddComponent<Camera>(); camera.tag="MainCamera";
            camera.transform.position=new Vector3(-22,14,-21); camera.transform.LookAt(new Vector3(-7,0,0));
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.10f,.16f,.22f);
            camera.nearClipPlane=.1f; camera.farClipPlane=150;
            camera.gameObject.AddComponent<AudioListener>(); camera.gameObject.AddComponent<ArenaFreeCamera>();
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            EditorSceneManager.SaveScene(scene,ScenePath);
            AssetDatabase.SaveAssets();
            ArenaValidation.Validate();
            Debug.Log("ARENA_A1_CREATED " + Application.unityVersion);
        }

        static Material Material(string name, Color color, bool unlit)
        {
            string path=Root+"/Materials/"+name+".mat";
            var shader=Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if(shader==null) throw new InvalidOperationException("URP shader missing. Check team packages.");
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null) { material=new Material(shader); AssetDatabase.CreateAsset(material,path); }
            material.shader=shader; material.SetColor("_BaseColor",color);
            if(material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness",.1f);
            EditorUtility.SetDirty(material); return material;
        }
        static Transform Child(Transform parent,string name)
        { var t=new GameObject(name).transform; t.SetParent(parent,false); return t; }
        static void Anchor(Transform parent,string name,Vector3 position)
        { var t=Child(parent,name); t.localPosition=position; }
        static void Box(Transform parent,string name,Vector3 position,Vector3 scale,Material material,bool collision=true)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Cube); o.name=name; o.transform.SetParent(parent,false);
            o.transform.localPosition=position; o.transform.localScale=scale; o.GetComponent<Renderer>().sharedMaterial=material;
            if(!collision) UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());
        }
        static void Line(Transform parent,string name,Vector3 a,Vector3 b,float width,Material material)
        {
            var line=Child(parent,name).gameObject.AddComponent<LineRenderer>(); line.useWorldSpace=false;
            line.sharedMaterial=material; line.positionCount=2; line.SetPosition(0,a); line.SetPosition(1,b);
            line.startWidth=line.endWidth=width;
        }
        static void Rectangle(Transform parent,string name,float x1,float x2,float halfWidth,Material m)
        {
            Line(parent,name+"Back",new Vector3(x1,.013f,-halfWidth),new Vector3(x1,.013f,halfWidth),.07f,m);
            Line(parent,name+"Left",new Vector3(x1,.013f,-halfWidth),new Vector3(x2,.013f,-halfWidth),.07f,m);
            Line(parent,name+"Right",new Vector3(x1,.013f,halfWidth),new Vector3(x2,.013f,halfWidth),.07f,m);
        }
        static void Player(Transform parent,string name,Vector3 position,Material material)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Capsule); o.name=name; o.transform.SetParent(parent,false);
            o.transform.localPosition=position; o.transform.localScale=new Vector3(.6f,.9f,.6f);
            o.GetComponent<Renderer>().sharedMaterial=material;
        }

        // Run in a separate editor invocation, after URP has initialized.
        public static void RenderPreview()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var camera=Camera.main;
            var target=new RenderTexture(1280,800,24);
            var previous=RenderTexture.active;
            bool previousAsync=ShaderUtil.allowAsyncCompilation;
            var image=new Texture2D(1280,800,TextureFormat.RGB24,false);
            try
            {
                ShaderUtil.allowAsyncCompilation=false;
                target.Create(); camera.aspect=1280f/800;
                var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
                RenderPipeline.SubmitRenderRequest(camera,request);
                RenderPipeline.SubmitRenderRequest(camera,request);
                RenderTexture.active=target; image.ReadPixels(new Rect(0,0,1280,800),0,0); image.Apply();
                Directory.CreateDirectory("LocalVerification");
                File.WriteAllBytes("LocalVerification/ArenaPreview.png",image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous; UnityEngine.Object.DestroyImmediate(image);
                ShaderUtil.allowAsyncCompilation=previousAsync;
                target.Release(); UnityEngine.Object.DestroyImmediate(target);
            }
            Debug.Log("ARENA_PREVIEW_RENDERED");
        }
    }
}
