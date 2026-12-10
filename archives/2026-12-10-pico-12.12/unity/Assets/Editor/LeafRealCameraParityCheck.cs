using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;

// Editor-only numerical migration check. Does not replace door-opening localization,
// activate a detector in the app, operate hardware, or certify physical corner accuracy.
public static class LeafRealCameraParityCheck
{
    [Serializable] public class Case
    {
        public string name, modelPath, input, expected, source;
        public int width, height;
    }
    [Serializable] public class Manifest { public Case[] cases; }
    static float[] ReadFloats(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length % 4 != 0) throw new InvalidDataException("Invalid float fixture: " + path);
        var values = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }
    public static void Run()
    {
        string directory = Environment.GetEnvironmentVariable("SUZUME_REAL_LEAF_CHECK_OUTPUT");
        if (String.IsNullOrEmpty(directory)) throw new Exception("SUZUME_REAL_LEAF_CHECK_OUTPUT required");
        var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(directory, "输入清单.json")));
        if (manifest == null || manifest.cases == null || manifest.cases.Length == 0)
            throw new Exception("No parity cases; an empty check must not pass");
        var lines = new List<string>{"case,source,max_logit_error,mean_logit_error,max_probability_error,changed_corner_peaks"};
        var workers = new Dictionary<string,IWorker>();
        bool previous = Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        bool passed = true;
        int count = 0;
        try
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously = true;
            foreach (var c in manifest.cases)
            {
                if (!c.modelPath.StartsWith("Assets/Editor/LeafRealCameraModels/", StringComparison.Ordinal))
                    throw new Exception("Only isolated editor candidates may be checked");
                if (!workers.TryGetValue(c.modelPath, out var worker))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<NNModel>(c.modelPath);
                    if (asset == null) throw new Exception("ONNX import failed: " + c.modelPath);
                    worker = WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst, ModelLoader.Load(asset));
                    workers.Add(c.modelPath, worker);
                }
                var input = ReadFloats(Path.Combine(directory,c.input));
                var expected = ReadFloats(Path.Combine(directory,c.expected));
                if (input.Length != c.width*c.height*5 || expected.Length != input.Length)
                    throw new Exception("Invalid 5-channel fixture shape: " + c.name);
                using (var tensor = new Tensor(1,c.height,c.width,5,input))
                {
                    worker.Execute(tensor);
                    var actual = worker.PeekOutput().ToReadOnlyArray();
                    if (actual.Length != expected.Length) throw new Exception("Output shape differs: " + c.name);
                    double maximum=0, mean=0, probability=0;
                    for (int i=0;i<actual.Length;i++)
                    {
                        if (float.IsNaN(actual[i]) || float.IsInfinity(actual[i])) throw new Exception("Nonfinite: " + c.name);
                        double error=Math.Abs(actual[i]-expected[i]);
                        maximum=Math.Max(maximum,error); mean+=error;
                        double p=1/(1+Math.Exp(-actual[i])), q=1/(1+Math.Exp(-expected[i]));
                        probability=Math.Max(probability,Math.Abs(p-q));
                    }
                    int peaks=0;
                    for (int channel=0;channel<4;channel++)
                    {
                        int a=channel,b=channel;
                        for (int i=channel;i<actual.Length;i+=5)
                        { if(actual[i]>actual[a])a=i; if(expected[i]>expected[b])b=i; }
                        if(a!=b)peaks++;
                    }
                    bool good=maximum<.005 && probability<.001 && peaks==0;
                    passed&=good;count++;
                    lines.Add(c.name+","+c.source+","+maximum.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+
                        (mean/actual.Length).ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+
                        probability.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+peaks);
                    Debug.Log("[LeafRealCameraParity] "+c.name+" pass="+good+" max_error="+maximum);
                }
            }
        }
        finally
        {
            foreach(var worker in workers.Values)worker.Dispose();
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=previous;
        }
        File.WriteAllLines(Path.Combine(directory,"Unity实拍模型输出核对.csv"),lines);
        File.WriteAllText(Path.Combine(directory,"Unity实拍模型兼容结论.txt"),
            "numerical_parity_pass="+passed.ToString().ToLowerInvariant()+"\ncases="+count+
            "\nbackend=CSharpBurst\nmodels_in_editor_only=true\nruntime_activated=false\nphysical_accuracy_verified=false\npico_performance_verified=false\n");
        if(!passed)throw new Exception("Real-camera candidate output mismatch. Do not activate.");
        Debug.Log("[LeafRealCameraParity] PASS "+count+" fixtures, numerical parity only");
    }
}
