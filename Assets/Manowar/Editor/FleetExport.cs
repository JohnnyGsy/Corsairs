#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEngine;

internal static class FleetExport
{
    [MenuItem("Corsairs/Collect Corvette and Frigate")]
    static void Collect(){
        string root=EditorUtility.OpenFolderPanel("Выбери папку ГПК или RESOURCE","","");
        if(string.IsNullOrEmpty(root)) return;
        if(!Path.GetFileName(root).Equals("RESOURCE",StringComparison.OrdinalIgnoreCase))
            root=Path.Combine(root,"RESOURCE");
        try{
            var paths=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string relative){
                if(!File.Exists(Path.Combine(root,relative))) throw new FileNotFoundException(relative);
                paths.Add(relative);
            }
            foreach(string id in new[]{"Corvette1","Frigate1"}){
                string models="MODELS/Ships/"+id+"/";
                Add(models+id.ToLowerInvariant()+".gm");
                Add(models+id.ToLowerInvariant()+"_path.gm");
                Add("MODELS/Ships/SAILORSPOINTS/"+id+".ini");
                Add("Textures/INTERFACES/SHIPS/"+id.Substring(0,id.Length-1).ToLowerInvariant()+".tga.tx");
                foreach(string gm in Directory.GetFiles(Path.Combine(root,models),"*.gm")){
                    Add(models+Path.GetFileName(gm));
                    using var stream=File.OpenRead(gm);
                    using var reader=new BinaryReader(stream);
                    stream.Position=8;
                    int length=reader.ReadInt32();
                    if(length<0 || length>stream.Length-72) throw new InvalidDataException(gm);
                    stream.Position=72;
                    foreach(var name in Encoding.ASCII.GetString(reader.ReadBytes(length)).Split('\0'))
                        if(name.EndsWith(".tga",StringComparison.OrdinalIgnoreCase))
                            names.Add(Path.GetFileName(name)+".tx");
                }
                for(int i=1;i<=3;i++){
                    var folder="Textures/Ships/"+id+"/Hull"+i+"/";
                    Add(folder+"bortout"+id.ToLowerInvariant()+".tga.tx");
                }
            }
            // Shared ship textures only, never walk the rest of the installation.
            foreach(var dir in new[]{"Textures/Ships/","Textures/"}){
                foreach(var file in Directory.GetFiles(Path.Combine(root,dir),"*.tx"))
                    if(names.Contains(Path.GetFileName(file))) Add(dir+Path.GetFileName(file));
            }
            string output=EditorUtility.SaveFilePanel("Сохранить архив вне проекта",
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"GPK_Fleet","zip");
            if(string.IsNullOrEmpty(output)) return;
            using(var file=File.Create(output))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                foreach(var path in paths){
                    var entry=zip.CreateEntry("RESOURCE/"+path,System.IO.Compression.CompressionLevel.Optimal);
                    using var input=File.OpenRead(Path.Combine(root,path));
                    using var dest=entry.Open();
                    input.CopyTo(dest);
                }
            }
            EditorUtility.RevealInFinder(output);
            Debug.Log("Собрано файлов — "+paths.Count+" • "+output);
        }catch(Exception ex){
            Debug.LogError("Не удалось собрать корвет и фрегат. Проверь папку игры. "+ex.Message);
        }
    }
}
#endif
