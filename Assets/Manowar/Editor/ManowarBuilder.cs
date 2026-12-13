using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;

public static class ManowarBuilder
{
    const string Base = "Assets/Manowar/";
    [MenuItem("Tools/Manowar/Hull 1")] static void First() => Build("Hull1");
    [MenuItem("Tools/Manowar/Hull 2")] static void Second() => Build("Hull2");
    [MenuItem("Tools/Manowar/Hull 3")] static void Third() => Build("Hull3");

    static void Build(string hull)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (!shader) throw new InvalidOperationException("Use a Universal 3D project.");
        var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets/Manowar", hull));
        if (string.IsNullOrEmpty(folder)) throw new IOException("Cannot create output folder");
        var materials = new Dictionary<string,Material>();
        Material Paint(string key)
        {
            if (key == "bortoutmanowar1") key = hull;
            if (materials.TryGetValue(key, out var existing)) return existing;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Base+key+".png");
            if (!tex) throw new IOException("Missing texture "+key);
            var mat = new Material(shader) { name = key, mainTexture = tex };
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",0.23f);
            AssetDatabase.CreateAsset(mat,folder+"/"+key+".mat");
            materials.Add(key,mat);
            return mat;
        }
        var root = new GameObject("Manowar1_"+hull);
        var seen = new HashSet<string>();
        void Part(string key, Transform parent, Vector3 offset)
        {
            string path = Base+"Editor/Data/"+key+".bytes";
            if (!File.Exists(path) || !seen.Add(key)) return;
            var b = File.ReadAllBytes(path);
            int I(int p) => BitConverter.ToInt32(b,p);
            float F(int p) => BitConverter.ToSingle(b,p);
            Vector3 V(int p) => new Vector3(F(p),F(p+4),F(p+8));
            string Name(int pos) {
                int p = 72 + I(pos);
                return System.Text.Encoding.ASCII.GetString(b,p,Array.IndexOf(b,(byte)0,p)-p).ToLowerInvariant();
            }
            // Static GM layout for the supplied Manowar1 files only.
            int tex = 72+I(8)+4*I(12), mat = tex+4*I(16);
            int labels = mat+56*I(20), objects = labels+108*I(28);
            int triangles = objects+104*I(32), vertices = triangles+6*I(36)+8;
            if (I(24)!=0 || I(40)!=1 || I(vertices-8)!=0) throw new InvalidDataException(key);
            var part = new GameObject(key);
            part.transform.SetParent(parent,false);
            part.transform.localPosition = offset;
            for(int r=0;r<I(32);r++){
                int o=objects+104*r;
                int count=I(o+40), start=vertices+36*I(o+44);
                var points=new Vector3[count];
                var normals=new Vector3[count];
                var uv=new Vector2[count];
                for(int a=0;a<count;a++){
                    int p=start+36*a;
                    points[a]=V(p);
                    normals[a]=V(p+12);
                    uv[a]=new Vector2(F(p+28),1-F(p+32));
                }
                var indices=new int[3*I(o+32)];
                for(int a=0;a<indices.Length;a++)
                    indices[a]=BitConverter.ToUInt16(b,triangles+6*I(o+36)+2*a);
                var mesh=new Mesh { name=key+"_"+r, vertices=points, normals=normals, uv=uv, triangles=indices };
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                AssetDatabase.CreateAsset(mesh,folder+"/"+mesh.name+".asset");
                var obj=new GameObject(mesh.name);
                obj.transform.SetParent(part.transform,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                string surface=Name(tex+4*I(mat+56*I(o+48)+40));
                obj.AddComponent<MeshRenderer>().sharedMaterial=Paint(Path.GetFileNameWithoutExtension(surface));
            }
            for(int a=0;a<I(28);a++){
                int p=labels+108*a;
                string child=Name(p+4);
                if(child!="path") Part("manowar1_"+child,part.transform,V(p+60));
            }
            if(key.EndsWith("_night")) part.SetActive(false);
        }
        GameObject prefab;
        try {
            Part("manowar1",root.transform,Vector3.zero);
            if(seen.Count!=18) throw new InvalidDataException("Expected 18 parts, found "+seen.Count);
            prefab=PrefabUtility.SaveAsPrefabAsset(root,folder+"/Manowar1.prefab");
            AssetDatabase.SaveAssets();
        } finally { UnityEngine.Object.DestroyImmediate(root); }
        var ship=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(ship,"Add Manowar");
        Selection.activeGameObject=ship;
        if(SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.FrameSelected();
    }
}
