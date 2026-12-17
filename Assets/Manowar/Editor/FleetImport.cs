#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

internal static class FleetImport
{
    const string Base="Assets/Manowar/";
    const string Output=Base+"Resources/Fleet/";
    // The static GM reader below is limited to these two verified sets.
    static readonly Dictionary<string,string> Hashes=new(){
        {"corvette1.gm","d3cc96d266466507b7819161d944732a63840c26a97664981ec9f0316211b588"},
        {"corvette1_fonar_day.gm","11b600cfcd6f6ae1e5aa7f1d8798659d602e7ffe1224a2107ea125380b182e25"},
        {"corvette1_fonar_night.gm","d857812d7157f86fbbc3c690c2427a88f3525917851b97f7ecd0bba7f266c337"},
        {"corvette1_mast1.gm","0b4a0e65ecb8ff131a382014d6c235fd98929f948bd738b6e5753b34cb9af3df"},
        {"corvette1_mast2.gm","978bf2377660be3db54f85e627c5173cdd8ecd8392a3bf02dec034d5b8b53387"},
        {"corvette1_mast3.gm","6ebca61dd8e588a2b9522891948ceae6e63d751022228976a5be368bc70fb3a4"},
        {"corvette1_mast4.gm","f34a1491bfe3d444ea2b34f38b133e3212121545eb3535d8c9472fd3f6072444"},
        {"corvette1_path.gm","40146ed75e280797b2fcf6189cae79228ee49b7815d2b772a366c5c68e0279e2"},
        {"corvette1_rey_a1.gm","0514c1de24064f005ae80b73afddec7b634435a986ec3d3028b63651aed35376"},
        {"corvette1_rey_a2.gm","c5e919fa4d20e0c967af4f477e70d1f64f28d6037eb4cbec294bba30daf7e048"},
        {"corvette1_rey_a3.gm","43bc1d42ede29903a65466648367c7cc28af6b162aa9f0b54f4ecd7467e17e17"},
        {"corvette1_rey_a4.gm","91a6c62f93c0d50ad3ffa01d420e74d68c6acff2deba0cc87a8860cb81d69cc5"},
        {"corvette1_rey_b2.gm","d7efbed57b71dd50153035cb395ad59c63e219733ab2efcdbca6a43789dab9ce"},
        {"corvette1_rey_b3.gm","6a404dfe80c70aa31b5f63bdab35eb9c4d1dc766050acbce6e6678105ab1eb82"},
        {"corvette1_rey_b4.gm","0c895b4c7e92d514089fee044656b82d006188641761962a0c340be795ed09b2"},
        {"corvette1_rey_c2.gm","d41b8332f589068d6d5bfd14e3506127aeb8afffbc55d8275d85d2a9b8e3847e"},
        {"corvette1_rey_c3.gm","21de8f7730bdcde4a5fd58b3700124ca8af6b4aa31d6577ec99d49c70e5526e6"},
        {"frigate1.gm","c6a136121330832327bec1d47abe04c3705ba613739915ff4e30a8dac6244dd0"},
        {"frigate1_fonar_day.gm","b83152e6b2df7fee43799da368bf0fbdc7d29126356ce3eec733ac96681d8b9d"},
        {"frigate1_fonar_night.gm","1fdff00d1d30e0cff77c18bb1bbe34c22792f4900a01fd339875434fc3eeca6a"},
        {"frigate1_mast1.gm","381bd85c394f1233f2dcdf98dddefd02a7697a41f0efe7558dc2aa222c0e2c31"},
        {"frigate1_mast2.gm","6c3b94869c836f1482a4f94e6056ded5ec61e8e9ca15e98ba51611298fdb0fa9"},
        {"frigate1_mast3.gm","fcf8fbde99c03f3e43356033a97a836639f7052bc729b8b172ea69b48eaff903"},
        {"frigate1_mast4.gm","81cd948fd614d721e64a1e9e27253e285b0481fdb79d61897c3696a5b8a80109"},
        {"frigate1_path.gm","e0da6ffa68bee1483e06ba01656446707aff69fab60194e0e0a1aca8f22861df"},
        {"frigate1_rey_a1.gm","8a14a4027b74f2e456567f56022152ed873fe946e084f1bff1a95c8732e818e3"},
        {"frigate1_rey_a2.gm","cced7614f48635908be7129dccb8c18a6461d1708a1905d2abf53cd871d72428"},
        {"frigate1_rey_a3.gm","7608c7b9b5c6714370a0ff2721ce8b2a5d4a3b788a1c9970f7a10981abdedd6a"},
        {"frigate1_rey_a4.gm","91ead64d55ebd44245f2843a44d947f072d60947dbe745eac32362dcb97c3489"},
        {"frigate1_rey_b1.gm","7b1db81b3811bc7b38240f5edc5c88d5dd5e5f07dc203ff78bcd499adfcd3d1e"},
        {"frigate1_rey_b2.gm","f262b70ad53414482ebcb56d5d849562426a06c0b6d033828a177306d86b24ae"},
        {"frigate1_rey_b3.gm","edda7093d8d70481864a3f3730d6861ccdaac2a7de09be21e70f30880bf52c88"},
        {"frigate1_rey_b4.gm","310b0fe34e3939af0d662ba65cb5557f8f793c9bd9bf7393a5da5ac284c3c477"},
        {"hull1/bortoutcorvette1.tga.tx","5ec412668d6f16b9eb58d2f3cd03f2bc3dcb242a8f4824b2ef0ee224d8ab7d45"},
        {"hull2/bortoutcorvette1.tga.tx","121c2ccc42ca0e4e37842f3e77a858d31fbd6ee118ad17a3feedde75de2c1e8d"},
        {"hull3/bortoutcorvette1.tga.tx","d5878a6743ef7bc9a14723c77a50d6b4b4c5ab680bbfea164ccbc49906427f3c"},
        {"hull1/bortoutfrigate1.tga.tx","71720fc0bca0cf93d0b7cb860b34643088aeda6eb0fc811ad5109fd3dda9e0af"},
        {"hull2/bortoutfrigate1.tga.tx","142e8be9b41155f0ba314d163e4cf1eaf566dd42776835d7d77eb532e63ef879"},
        {"hull3/bortoutfrigate1.tga.tx","54b7e7c60086a7ccc4824437e038d7d7c6e819d8055008a14f8f0a936c455da4"},
    };

    [MenuItem("Corsairs/Import Fleet/Hull 1")] static void First()=>Import(1);
    [MenuItem("Corsairs/Import Fleet/Hull 2")] static void Second()=>Import(2);
    [MenuItem("Corsairs/Import Fleet/Hull 3")] static void Third()=>Import(3);

    static void Import(int hull){
        if(EditorApplication.isPlayingOrWillChangePlaymode){ Debug.LogWarning("Останови Play."); return; }
        string path=EditorUtility.OpenFilePanel("GPK_Fleet.zip","","zip");
        if(string.IsNullOrEmpty(path)) return;
        try{
            using var zip=new ZipArchive(File.OpenRead(path),ZipArchiveMode.Read);
            using var sha=SHA256.Create();
            var files=new Dictionary<string,byte[]>();
            foreach(var entry in zip.Entries){
                string name=entry.FullName.Replace('\\','/').ToLowerInvariant();
                var split=name.Split('/');
                string key=split[split.Length-1];
                if(key.EndsWith(".tx") && split.Length>1) key=split[split.Length-2]+"/"+key;
                if(!Hashes.TryGetValue(key,out string hash)) continue;
                if(entry.Length>2000000) throw new InvalidDataException(key);
                using var reader=new BinaryReader(entry.Open());
                var data=reader.ReadBytes((int)entry.Length);
                if(!hash.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(key);
                files.Add(key,data);
            }
            foreach(string key in Hashes.Keys) if(!files.ContainsKey(key)) throw new FileNotFoundException(key);
            foreach(string id in new[]{"Corvette1","Frigate1"}) Directory.CreateDirectory(Output+id);
            AssetDatabase.Refresh();
            Build("Corvette1",files,hull);
            Build("Frigate1",files,hull);
            AssetDatabase.SaveAssets();
            Debug.Log("Корвет и фрегат готовы. Запусти OceanTest и нажми F3.");
        }catch(Exception ex){ Debug.LogException(ex); }
    }

    static T Save<T>(T value,string path) where T:UnityEngine.Object{
        var old=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!old){ AssetDatabase.CreateAsset(value,path); return value; }
        EditorUtility.CopySerialized(value,old);
        EditorUtility.SetDirty(old);
        UnityEngine.Object.DestroyImmediate(value);
        return old;
    }

    static void Build(string id,Dictionary<string,byte[]> files,int hull){
        bool small=id=="Corvette1";
        string prefix=id.ToLowerInvariant(), folder=Output+id;
        var tx=files["hull"+hull+"/bortout"+prefix+".tga.tx"];
        var rawTex=new Texture2D(2048,1024,TextureFormat.DXT1,8,false){name=id+"Hull",anisoLevel=4};
        var blocks=new byte[tx.Length-24];
        Buffer.BlockCopy(tx,24,blocks,0,blocks.Length);
        rawTex.LoadRawTextureData(blocks);
        rawTex.Apply(false,false);
        var hullTex=Save(rawTex,folder+"/Hull.asset");
        var materials=new Dictionary<string,Material>();
        Material Paint(string key){
            if(materials.TryGetValue(key,out var cached)) return cached;
            var texture=key.StartsWith("bortout")?hullTex:AssetDatabase.LoadAssetAtPath<Texture2D>(Base+key+".png");
            if(!texture) throw new FileNotFoundException(key);
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=key};
            material.SetTexture("_BaseMap",texture);
            material.SetFloat("_Smoothness",.23f);
            return materials[key]=Save(material,folder+"/"+key+".mat");
        }
        var root=new GameObject(id);
        var seen = new HashSet<string>();
        void Part(string key, Transform parent, Vector3 offset)
        {
            if(!files.TryGetValue(key+".gm",out var b) || !seen.Add(key)) return;
            int I(int p) => BitConverter.ToInt32(b,p);
            float F(int p) => BitConverter.ToSingle(b,p);
            Vector3 V(int p) => new Vector3(F(p),F(p+4),F(p+8));
            string Name(int pos) {
                int p = 72 + I(pos);
                return System.Text.Encoding.ASCII.GetString(b,p,Array.IndexOf(b,(byte)0,p)-p).ToLowerInvariant();
            }
            // Static GM layout for the verified fleet files only.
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
                bool raw=Name(tex+4*I(mat+56*I(o+48)+40)).StartsWith("bortout");
                for(int a=0;a<count;a++){
                    int p=start+36*a;
                    points[a]=V(p);
                    normals[a]=V(p+12);
                    uv[a]=new Vector2(F(p+28),raw?F(p+32):1-F(p+32));
                }
                var indices=new int[3*I(o+32)];
                for(int a=0;a<indices.Length;a++)
                    indices[a]=BitConverter.ToUInt16(b,triangles+6*I(o+36)+2*a);
                var mesh=new Mesh { name=key+"_"+r, vertices=points, normals=normals, uv=uv, triangles=indices };
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                mesh=Save(mesh,folder+"/"+mesh.name+".asset");
                var obj=new GameObject(mesh.name);
                obj.transform.SetParent(part.transform,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                string surface=Name(tex+4*I(mat+56*I(o+48)+40));
                obj.AddComponent<MeshRenderer>().sharedMaterial=Paint(Path.GetFileNameWithoutExtension(surface));
            }
            for(int a=0;a<I(28);a++){
                int p=labels+108*a;
                string child=Name(p+4);
                if(child!="path") Part(prefix+"_"+child,part.transform,V(p+60));
            }
            if(key.EndsWith("_night")) part.SetActive(false);
        }

        try{
            Part(prefix,root.transform,Vector3.zero);
            if(seen.Count!=(small?16:15)) throw new InvalidDataException(id+" parts: "+seen.Count);
            root.AddComponent<ShipRig>();
            ShipRig.BuildRig(root.transform,prefix,files,small?15:12,small?66:63);
            if(!PrefabUtility.SaveAsPrefabAsset(root,Output+id+".prefab")) throw new IOException(id);
        }finally{ UnityEngine.Object.DestroyImmediate(root); }
    }
}
#endif
