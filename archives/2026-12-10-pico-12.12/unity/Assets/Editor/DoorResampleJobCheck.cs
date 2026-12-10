using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Unity.Barracuda;

public static class DoorResampleJobCheck
{
    public static void Run()
    {
        string dir=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");
        if(string.IsNullOrEmpty(dir))throw new Exception("output path required");
        bool previous=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        var rows=new List<string>{"batch,channels,source_h,source_w,target_h,target_w,bilinear,max_error"};
        int cases=0;double worst=0;var rng=new Random(202612045);
        int[][] shapes={new[]{1,1,7,9},new[]{1,9,5,4},new[]{9,1,4,5},new[]{3,5,6,10},
            new[]{7,11,3,5},new[]{4,6,27,48},new[]{27,48,54,96},new[]{3,7,3,7}};
        try
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
            foreach(var s in shapes)foreach(int channels in new[]{1,3,5,16})foreach(int batch in new[]{1,2})foreach(bool linear in new[]{false,true})
            {
                float[] values=new float[batch*s[0]*s[1]*channels];for(int i=0;i<values.Length;i++)values[i]=(float)(rng.NextDouble()*4-2);
                var reference=new ReferenceCPUOps();var optimized=new BurstCPUOps();
                try
                {
                    // Separate inputs: neither implementation can mutate the other's backing store.
                    using(var a=new Tensor(batch,s[0],s[1],channels,(float[])values.Clone()))
                    using(var b=new Tensor(batch,s[0],s[1],channels,(float[])values.Clone()))
                    using(var expected=reference.Resample2D(a,new[]{s[3],s[2]},linear))
                    using(var actual=optimized.Resample2D(b,new[]{s[3],s[2]},linear))
                    {
                        var x=expected.ToReadOnlyArray();var y=actual.ToReadOnlyArray();double error=0;
                        if(x.Length!=y.Length)throw new Exception("shape mismatch");
                        for(int i=0;i<x.Length;i++){if(float.IsNaN(y[i])||float.IsInfinity(y[i]))throw new Exception("nonfinite");error=Math.Max(error,Math.Abs(x[i]-y[i]));}
                        if(error>(linear?2e-5:0))throw new Exception("resampling changed "+error);
                        worst=Math.Max(worst,error);cases++;
                        rows.Add(batch+","+channels+","+s[0]+","+s[1]+","+s[2]+","+s[3]+","+linear+","+error.ToString("R"));
                        // Queue a second resize before reading it, exercising the first output's fence.
                        using(var pending=optimized.Resample2D(b,new[]{s[3],s[2]},linear))
                        using(var second=optimized.Resample2D(pending,new[]{s[1],s[0]},!linear))
                        using(var secondReference=reference.Resample2D(expected,new[]{s[1],s[0]},!linear))
                        {
                            var p=second.ToReadOnlyArray();var q=secondReference.ToReadOnlyArray();
                            for(int i=0;i<p.Length;i++)if(Math.Abs(p[i]-q[i])>3e-5)throw new Exception("chained resampling changed");
                        }
                    }
                }
                finally{reference.ResetAllocator(false);optimized.ResetAllocator(false);}
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=previous;}
        File.WriteAllLines(Path.Combine(dir,"缩放算子逐项核对.csv"),rows);
        File.WriteAllText(Path.Combine(dir,"缩放算子结论.txt"),"pass=true\ncases="+cases+"\nchained_cases="+cases+"\nmax_error="+worst.ToString("R")+"\nnearest_requires_bit_exact=true\npico_fps_measured=false\n");
        LeafCandidateInferenceCheck.RunWithScheduleProfile();
        // Scope is vision/rendering. The legacy aggregate also asserts motor travel
        // restrictions that the user explicitly removed; do not alter servo code here.
        DoorVisualReleaseCheck.Out=Path.Combine(dir,"原有视觉渲染20项");Directory.CreateDirectory(DoorVisualReleaseCheck.Out);
        foreach(string method in new[]{"ImageChecks","FusionChecks","RenderChecks"})
            typeof(DoorVisualReleaseCheck).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var visual=(List<string>)typeof(DoorVisualReleaseCheck).GetField("checks",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        File.WriteAllLines(Path.Combine(DoorVisualReleaseCheck.Out,"检查记录.txt"),visual);
        File.WriteAllText(Path.Combine(dir,"检查范围.txt"),"本轮覆盖缩放计算、模型数值、图像识别与渲染20项。旧总入口附带的舵机行程限制断言与用户已要求删除限制的逻辑冲突，未作为本轮视觉优化的验收条件；没有修改舵机代码。首次运行在该旧断言失败的日志已保留。\n");
        DoorResamplePairedCheck.Run();
    }
}
