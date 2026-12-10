using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
using Stopwatch=System.Diagnostics.Stopwatch;
public static class DoorBoundaryTopRound49Check
{
    [Serializable] public class Case{public string name,input,original,top;public int width,height;public bool hasQuad,accepted,applied;public Vector2[] quad,expected;}
    [Serializable] public class Manifest{public string model_asset;public Case[] cases;}
    [Serializable] public class Row{public string name;public float originalError,topError,cornerError;public bool topApplied;}
    [Serializable] public class Pair{public string name;public double[] oldMs=new double[6],newMs=new double[6],oldDecodeMs=new double[6],newDecodeMs=new double[6];}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public List<Pair> timings=new List<Pair>();public string scope="Desktop Unity CSharpBurst synchronous isolated benchmark; not live frame rate or PICO";public bool productionChanged=false,headsetTested=false;public int invariants;}
    static void Need(bool yes,string why){if(!yes)throw new Exception(why);}
    static float[] Floats(string file){var bytes=File.ReadAllBytes(file);var a=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,a,0,bytes.Length);return a;}
    static float Error(float[] a,float[] b){Need(a.Length==b.Length,"output length");float d=0;for(int i=0;i<a.Length;i++){Need(!float.IsNaN(a[i])&&!float.IsInfinity(a[i]),"finite output");d=Math.Max(d,Math.Abs(a[i]-b[i]));}return d;}
    static double Time(Action f){var w=Stopwatch.StartNew();for(int i=0;i<3;i++)f();return w.Elapsed.TotalMilliseconds/3;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND49_OUTPUT");var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"Unity运行参考.json")));var report=new Report();
        var asset=AssetDatabase.LoadAssetAtPath<NNModel>(manifest.model_asset);Need(asset!=null,"imported student model");var candidateModel=ModelLoader.Load(asset);var oldModel=ModelLoader.Load(Resources.Load<NNModel>("DoorBoundary/edge"));
        using(var old=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,oldModel))using(var candidate=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,candidateModel))
        {
            foreach(var f in manifest.cases)
            {
                using(var tensor=new Tensor(4,64,96,6,Floats(f.input)))
                {
                    candidate.Execute(tensor);var ot=candidate.PeekOutput("original_edges");var tt=candidate.PeekOutput("corrected_edges");var original=ot.ToReadOnlyArray();var top=tt.ToReadOnlyArray();
                    Need(ot.shape.batch==4&&ot.shape.height==64&&ot.shape.width==96&&ot.shape.channels==2,"original shape");Need(tt.shape.batch==1&&tt.shape.height==64&&tt.shape.width==96&&tt.shape.channels==1,"top shape");
                    var row=new Row{name=f.name,originalError=Error(original,Floats(f.original)),topError=Error(top,Floats(f.top))};Need(row.originalError<.0002f&&row.topError<.0002f,"model parity "+f.name);
                    if(f.hasQuad)
                    {
                        var chosen=DoorBoundaryTopRound49Math.Choose(original,top,f.quad,f.accepted,out row.topApplied);Need(row.topApplied==f.applied,"selection "+f.name);
                        for(int i=0;i<chosen.Length;i++)if(i>=64*96*2||i%2==1)Need(chosen[i].Equals(original[i]),"other edge and region unchanged "+f.name);
                        var q=DoorBoundaryMath.Decode(chosen,f.quad,f.accepted,f.width,f.height,out _);for(int k=0;k<4;k++)row.cornerError=Math.Max(row.cornerError,Vector2.Distance(q[k],f.expected[k]));Need(row.cornerError<.002f,"corner parity "+f.name);report.invariants+=3;
                    }
                    report.rows.Add(row);
                }
            }
            var selected=new List<Case>();for(int i=0;i<13;i++)selected.Add(manifest.cases[(int)Math.Floor(i*79d/12)]);
            var inputs=new List<float[]>();var originals=new List<float[]>();var tops=new List<float[]>();
            foreach(var f in selected){inputs.Add(Floats(f.input));originals.Add(Floats(f.original));tops.Add(Floats(f.top));report.timings.Add(new Pair{name=f.name});}
            for(int warm=0;warm<8;warm++)using(var t=new Tensor(4,64,96,6,inputs[warm])){old.Execute(t);old.PeekOutput().ToReadOnlyArray();candidate.Execute(t);candidate.PeekOutput("original_edges").ToReadOnlyArray();candidate.PeekOutput("corrected_edges").ToReadOnlyArray();}
            for(int round=0;round<6;round++)for(int j=0;j<13;j++)
            {
                int i=round%2==0?j:12-j;var f=selected[i];var pair=report.timings[i];using(var t=new Tensor(4,64,96,6,inputs[i]))
                {
                    Action a=()=>{old.Execute(t);old.PeekOutput().ToReadOnlyArray();},b=()=>{candidate.Execute(t);candidate.PeekOutput("original_edges").ToReadOnlyArray();candidate.PeekOutput("corrected_edges").ToReadOnlyArray();};
                    Action da=()=>{DoorBoundaryMath.Decode(originals[i],f.quad,f.accepted,f.width,f.height,out _);},db=()=>{var logits=DoorBoundaryTopRound49Math.Choose(originals[i],tops[i],f.quad,f.accepted,out _);DoorBoundaryMath.Decode(logits,f.quad,f.accepted,f.width,f.height,out _);};
                    if(round%2==0){pair.oldMs[round]=Time(a);pair.newMs[round]=Time(b);pair.oldDecodeMs[round]=Time(da);pair.newDecodeMs[round]=Time(db);}
                    else{pair.newMs[round]=Time(b);pair.oldMs[round]=Time(a);pair.newDecodeMs[round]=Time(db);pair.oldDecodeMs[round]=Time(da);}
                }
            }
        }
        File.WriteAllText(Path.Combine(root,"Unity纠错核验与计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Top49] PASS "+report.rows.Count);
    }
}
