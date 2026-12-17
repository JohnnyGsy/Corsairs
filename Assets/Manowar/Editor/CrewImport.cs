#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

internal static class CrewImport
{
    // Fixed layouts and point indices in DeckCrew apply to this asset set only.
    static readonly (string name,string hash)[] Files = {
        ("Lo_man_1.gm", "85542c44340a2bf144201ea3337e8a94ca082b935adfba99d46b0fbf34ba5571"),
        ("Lo_man_2.gm", "f298793e0bec980dc77da8ec22ad6fee4a736702e2cae083d87e1f8c9676fee7"),
        ("Lo_man_3.gm", "e014e04d18601de20c75da4d5213611d3d7bd3712780c2f4d1e7de7ec3348e9f"),
        ("Lo_man_kamzol_1.gm", "0646a983e43e7518c8c2724c93eea5f1c3a641233a81c6a8d22022d449e49881"),
        ("Lo_man_kamzol_2.gm", "85542c44340a2bf144201ea3337e8a94ca082b935adfba99d46b0fbf34ba5571"),
        ("Lo_man_kamzol_3.gm", "f298793e0bec980dc77da8ec22ad6fee4a736702e2cae083d87e1f8c9676fee7"),
        ("Lo_Man.an", "92c9b305a97c3d8b778d619c9d742a6d68cc6ed596635f60673a010812e12239"),
        ("lowmen.tga.tx", "fbdbb571b4a24b321485d4382179f5106cb478ffdb0da842e1fe2edf52d3fdf0"),
        ("Manowar1.ini", "41306e1a0aee2c4ecc417f959d160e3f4f6ac1db715da989b17a560114472429"),
    };

    const string asset="Assets/Manowar/Resources/LocalCrew.bytes";
    const string SessionKey="Corsairs.CrewChecked.064";

    [InitializeOnLoadMethod]
    static void Register(){
        EditorApplication.playModeStateChanged-=OnPlay;
        EditorApplication.playModeStateChanged+=OnPlay;
        if(!Application.isBatchMode && !SessionState.GetBool(SessionKey,false))
            EditorApplication.delayCall+=OnOpen;
    }

    static void OnOpen(){
        if(EditorApplication.isCompiling || EditorApplication.isUpdating){
            EditorApplication.delayCall+=OnOpen;
            return;
        }
        SessionState.SetBool(SessionKey,true);
        if(!EditorApplication.isPlayingOrWillChangePlaymode) Check(false);
    }

    static void OnPlay(PlayModeStateChange state){
        if(state==PlayModeStateChange.ExitingEditMode &&
           UnityEngine.Object.FindFirstObjectByType<SeaTrial>()!=null) Check(false);
    }

    [MenuItem("Corsairs/Check Crew Resources")]
    static void ManualCheck()=>Check(true);

    static void Check(bool reportSuccess){
        var path=Resources.Load<TextAsset>("manowar1_path");
        var data=AssetDatabase.LoadAssetAtPath<TextAsset>(asset);
        if(!path) Debug.LogError("Нет manowar1_path.bytes. Восстанови файл из Git в Assets/Manowar/Resources для ходьбы и экипажа.");
        if(!data || !DeckCrew.ValidCrewData(data.bytes)){
            var reason=data ? "Повреждён или несовместим " : "Отсутствует ";
            Debug.LogWarning(reason+asset+". Матросы не появятся. Вне Play выбери Corsairs → Import Crew v2 и открой GPK_Crew_v2.zip.");
            return;
        }
        if(path && reportSuccess) Debug.Log("Экипаж готов. LocalCrew.bytes проверен, manowar1_path.bytes найден. Запусти OceanTest.");
    }

    [MenuItem("Corsairs/Import Crew v2")]
    static void Import(){
        if(EditorApplication.isPlayingOrWillChangePlaymode){
            Debug.LogWarning("Останови Play перед импортом.");
            return;
        }
        var path=EditorUtility.OpenFilePanel("GPK_Crew_v2.zip","","zip");
        if(string.IsNullOrEmpty(path)) return;
        try {
            using var zip=new ZipArchive(File.OpenRead(path),ZipArchiveMode.Read);
            using var sha=SHA256.Create();
            using var buffer=new MemoryStream();
            using var writer=new BinaryWriter(buffer);
            foreach(var file in Files){
                var entry=zip.GetEntry(file.name);
                if(entry==null || entry.Length>250000) throw new InvalidDataException(file.name);
                using var input=new BinaryReader(entry.Open());
                var data=input.ReadBytes((int)entry.Length);
                var hash=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
                if(!string.Equals(hash,file.hash,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(file.name);
                writer.Write(data.Length);
                writer.Write(data);
            }
            var payload=buffer.ToArray();
            if(!DeckCrew.ValidCrewData(payload)) throw new InvalidDataException("LocalCrew.bytes");
            Directory.CreateDirectory("Assets/Manowar/Resources");
            File.WriteAllBytes(asset,payload);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceUpdate);
            Check(true);
        } catch(Exception ex){
            Debug.LogError("Проверь GPK_Crew_v2.zip — "+ex.Message);
        }
    }
}
#endif
