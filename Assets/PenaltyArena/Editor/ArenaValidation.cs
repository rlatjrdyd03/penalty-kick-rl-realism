using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PenaltyKickRL.EditorTools
{
    public static class ArenaValidation
    {
        [MenuItem("Penalty/A1/Validate Arena")]
        public static void Validate()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArenaBuilder.PrefabPath);
            Require(prefab!=null,"Arena prefab exists");
            var root=prefab.transform;
            Require(root.localPosition==Vector3.zero && root.localScale==Vector3.one,"Root origin and scale");
            var left=root.Find("GoalFrame/LeftPost");
            var right=root.Find("GoalFrame/RightPost");
            var crossbar=root.Find("GoalFrame/Crossbar");
            Near((right.localPosition.z-right.localScale.z/2)-(left.localPosition.z+left.localScale.z/2),7.32f,"Inner goal width");
            Near(crossbar.localPosition.y-crossbar.localScale.y/2,2.44f,"Inner goal height");
            Near(root.Find("Anchors/BallStart").localPosition.x,-11,"Penalty distance");
            Require(prefab.GetComponentsInChildren<Collider>().Length==4,"Only ground and three goal colliders");
            Require(prefab.GetComponentsInChildren<Camera>().Length==0,"Camera outside arena prefab");
            Require(prefab.GetComponentsInChildren<Rigidbody>().Length==0,"Dynamic objects outside arena prefab");
            foreach(var line in prefab.GetComponentsInChildren<LineRenderer>())
                Require(!line.useWorldSpace,"Lines follow prefab transform");
            foreach(var renderer in prefab.GetComponentsInChildren<Renderer>())
                foreach(var material in renderer.sharedMaterials)
                    Require(material!=null && material.shader!=null && material.shader.name.StartsWith("Universal Render Pipeline/"),"URP material: "+renderer.name);

            if (Application.isPlaying) ValidatePhysics(prefab);
            Directory.CreateDirectory("LocalVerification");
            File.WriteAllText("LocalVerification/A1-validation.txt",
                "PASS\nUnity: "+Application.unityVersion+"\nInner opening 7.32 x 2.44m; distance 11m; four colliders; URP materials; local lines.\nPhysics checked: "+Application.isPlaying+"\n");
            Debug.Log("ARENA_A1_VALIDATION_PASS");
        }

        static void ValidatePhysics(GameObject prefab)
        {
            var scene=SceneManager.CreateScene("ArenaPhysicsValidation",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            try
            {
                var instance=UnityEngine.Object.Instantiate(prefab);
                SceneManager.MoveGameObjectToScene(instance,scene);
                var ball=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                SceneManager.MoveGameObjectToScene(ball,scene);
                ball.transform.position=new Vector3(-11,1,0); ball.transform.localScale=Vector3.one*.22f;
                var body=ball.AddComponent<Rigidbody>(); body.mass=.43f; body.constraints=RigidbodyConstraints.FreezeRotation;
                var physics=scene.GetPhysicsScene();
                for(int i=0;i<100;i++) physics.Simulate(.02f);
                Near(body.position.y,.11f,"Ball rests on ground",.025f);
                Require(physics.Raycast(new Vector3(-1,1,-3.72f),Vector3.right,out var hit,3),"Post collision");
                Require(hit.collider.name=="LeftPost","Ray hits goal post");
                Require(!physics.Raycast(new Vector3(-1,1,0),Vector3.right,out _,3),"Goal mouth is open");
                instance.transform.position=new Vector3(40,0,10);
                physics.Simulate(.02f);
                Require(physics.Raycast(new Vector3(39,1,6.28f),Vector3.right,out _,3),"Translated prefab collision");
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            Debug.Log("ARENA_PHYSICS_PASS");
        }
        static void Near(float actual,float expected,string message,float tolerance=.001f)
        { Require(Mathf.Abs(actual-expected)<=tolerance,message+": "+actual+" expected "+expected); }
        static void Require(bool condition,string message)
        { if(!condition) throw new InvalidOperationException("A1 validation failed: "+message); }
    }
}
