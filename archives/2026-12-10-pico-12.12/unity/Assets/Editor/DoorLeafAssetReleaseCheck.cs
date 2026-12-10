using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Barracuda;
using UnityEngine;

public static class DoorLeafAssetReleaseCheck
{
    [Serializable] class Row{public string name,sha256;public int bytes;}
    [Serializable] class Report{public List<Row> models=new List<Row>();}
    public static void Export()
    {
        var output=Environment.GetEnvironmentVariable("SUZUME_RELEASE_ASSET_CHECK");if(string.IsNullOrEmpty(output))throw new Exception("output required");var report=new Report();
        foreach(var name in new[]{"global","local"})
        {
            var asset=Resources.Load<NNModel>("DoorLeaf/"+name);if(asset?.modelData?.Value==null)throw new Exception("missing "+name);var data=asset.modelData.Value;
            using(var h=SHA256.Create())report.models.Add(new Row{name=name,bytes=data.Length,sha256=BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant()});
        }
        File.WriteAllText(output,JsonUtility.ToJson(report,true));Debug.Log("[DoorLeafAssetReleaseCheck] exported exact imported model byte hashes");
    }
}
