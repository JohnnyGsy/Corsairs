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
            const string asset="Assets/Manowar/Resources/LocalCrew.bytes";
            File.WriteAllBytes(asset,buffer.ToArray());
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceUpdate);
            Debug.Log("Экипаж импортирован. Запусти OceanTest.");
        } catch(Exception ex){
            Debug.LogError("Проверь GPK_Crew_v2.zip — "+ex.Message);
        }
    }
}
#endif
