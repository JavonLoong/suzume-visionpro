using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
using Stopwatch=System.Diagnostics.Stopwatch;

public static class DoorBoundaryRound29Check
{
    [Serializable] public class Case{public string name,rgba,input,expected_logits;public int width,height;public bool accepted,negative;public Vector2[] quad,expected_quad;}
    [Serializable] public class Manifest{public Case[] cases;}
    [Serializable] public class Row{public string name;public float inputMaxError,logitMaxError,cornerDifference;public int inputDifferences;public double prepareMs,decodeMs;public Vector2[] quad;public DoorBoundaryRound29Math.Edge[] edges;}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public string scope="Actual C# RGBA sampling, Unity model inference, C# decoder. Isolated replay, not full application or PICO.";}
    static float[] Floats(string p){var b=File.ReadAllBytes(p);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a;}
    static void Write(string p,float[] a){var b=new byte[a.Length*4];Buffer.BlockCopy(a,0,b,0,b.Length);File.WriteAllBytes(p,b);}
    static int MathChecks()
    {
        int checks=0;Action<bool,string> check=(ok,text)=>{if(!ok)throw new Exception("boundary math: "+text);checks++;};
        var q=new[]{new Vector2(50,50),new Vector2(150,50),new Vector2(150,250),new Vector2(50,250)};
        Func<float,float,int,float[]> heat=(shift,confidence,support)=>{
            var z=new float[4*64*96*2];float center=(shift+30)/(30*2.25f)*63;
            for(int k=0;k<4;k++)for(int y=0;y<64;y++)for(int x=0;x<96;x++){double p=confidence*Math.Exp(-.5*Math.Pow((y-center)/1.2,2));if(x>=support)p=1e-6;p=Math.Max(1e-6,Math.Min(1-1e-6,p));z[((k*64+y)*96+x)*2]=(float)Math.Log(p/(1-p));}return z;};
        foreach(float shift in new[]{-5f,-2f,0f,2f,5f})
        {
            var outq=DoorBoundaryRound29Math.Decode(heat(shift,.8f,96),q,false,400,400,out _);float s=shift*.5f;
            var wanted=new[]{new Vector2(50+s,50+s),new Vector2(150-s,50+s),new Vector2(150-s,250-s),new Vector2(50+s,250-s)};
            for(int k=0;k<4;k++)check(Vector2.Distance(outq[k],wanted[k])<.08f,"known geometric inset");
        }
        foreach(var z in new[]{heat(4,.05f,96),heat(4,.8f,40),heat(34,.8f,96),new float[4*64*96*2]})
        {var outq=DoorBoundaryRound29Math.Decode(z,q,false,400,400,out _);for(int k=0;k<4;k++)check(outq[k]==q[k],"uncertain edge retains input");}
        var accepted=DoorBoundaryRound29Math.Decode(null,q,true,400,400,out _);check(accepted[0]==q[0]&&!ReferenceEquals(accepted,q),"accepted template bypass and owned result");
        var bytes=new byte[4];bytes[0]=21;bytes[1]=101;bytes[2]=203;bytes[3]=255;var input=new float[4*64*96*6];DoorBoundaryRound29Math.Prepare(bytes,1,1,q,input);
        bool constant=true;for(int i=0;i<input.Length;i+=6)constant&=input[i]==203/255f&&input[i+1]==101/255f&&input[i+2]==21/255f;check(constant,"constant image reflected sampling and BGR order");
        bool rejected=false;try{DoorBoundaryRound29Math.Prepare(bytes,1,1,new Vector2[4],input);}catch(ArgumentException){rejected=true;}check(rejected,"degenerate quad rejected");
        var bad=(Vector2[])q.Clone();bad[0].x=float.NaN;rejected=false;try{DoorBoundaryRound29Math.Prepare(bytes,1,1,bad,input);}catch(ArgumentException){rejected=true;}check(rejected,"nonfinite quad rejected");
        check(q[0]==new Vector2(50,50)&&q[2]==new Vector2(150,250),"input corners remain unchanged");return checks;
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND29_OUTPUT");int mathChecks=MathChecks();File.WriteAllText(Path.Combine(root,"解析几何检查.txt"),"passed="+mathChecks);var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"移植运行参考.json")));var report=new Report();
        string folder=Path.Combine(root,"CSharp中间输出");Directory.CreateDirectory(folder);
        var model=ModelLoader.Load(AssetDatabase.LoadAssetAtPath<NNModel>("Assets/Editor/DoorBoundaryResearch/edge_phase_batch4.onnx"));
        using(var worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model))
        {
            foreach(var f in manifest.cases)
            {
                var row=new Row{name=f.name};var rgba=File.ReadAllBytes(f.rgba);var input=new float[4*64*96*6];var watch=Stopwatch.StartNew();DoorBoundaryRound29Math.Prepare(rgba,f.width,f.height,f.quad,input);row.prepareMs=watch.Elapsed.TotalMilliseconds;
                var expected=Floats(f.input);for(int i=0;i<input.Length;i++){float d=Math.Abs(input[i]-expected[i]);row.inputMaxError=Math.Max(row.inputMaxError,d);if(d>1e-6)row.inputDifferences++;}
                Write(Path.Combine(folder,f.name+"_input.f32"),input);
                using(var tensor=new Tensor(4,64,96,6,input))
                {
                    worker.Execute(tensor);var logits=worker.PeekOutput().ToReadOnlyArray();var expectedLogits=Floats(f.expected_logits);for(int i=0;i<logits.Length;i++)row.logitMaxError=Math.Max(row.logitMaxError,Math.Abs(logits[i]-expectedLogits[i]));
                    watch.Restart();row.quad=DoorBoundaryRound29Math.Decode(logits,f.quad,f.accepted,f.width,f.height,out row.edges);row.decodeMs=watch.Elapsed.TotalMilliseconds;
                    Write(Path.Combine(folder,f.name+"_logits.f32"),logits);
                }
                if(!f.negative)for(int k=0;k<4;k++)row.cornerDifference=Math.Max(row.cornerDifference,Vector2.Distance(row.quad[k],f.expected_quad[k]));
                report.rows.Add(row);Debug.Log("[Boundary29] "+f.name+" input="+row.inputMaxError+" logits="+row.logitMaxError+" corners="+row.cornerDifference);
            }
        }
        File.WriteAllText(Path.Combine(root,"CSharp完整候选核验.json"),JsonUtility.ToJson(report,true));Debug.Log("[Boundary29] COMPLETE "+report.rows.Count);
    }
}
