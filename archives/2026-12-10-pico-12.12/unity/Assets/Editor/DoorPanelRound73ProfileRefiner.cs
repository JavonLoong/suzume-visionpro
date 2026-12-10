using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

// Pure managed port of P13 inverse-compositional face/rim refinement.
// Used by explicit one-shot leaf placement after replay parity checks.
// No ECC ambiguity fallback yet; physical/PICO accuracy remains unverified.
// This never changes detection availability, establishes a hinge, or sets a world anchor.
public sealed class DoorPanelRound73ProfileRefiner
{
    public const int Samples=14400;
    public sealed class Template{public int source;public byte[] patch;public float[] descriptor,target,solve;}
    [Serializable] public class Alignment{public float cc;public float[] warp;public int iterations;}
    [Serializable] public class Candidate{public int slot,source,iterations;public float cc,initialSimilarity,maxShift,selectionScore;public Vector2[] corners;public bool geometryValid,regionValid;public float[] regionScores;}
    [Serializable] public class Result{public Vector2[] corners;public bool accepted,ambiguous,precisionVerified=false,crossSourceConsensusRequired=false;public bool boundaryAttempted,boundaryApplied;public string boundaryReason;public double boundaryMilliseconds,boundaryMaximumSliceMilliseconds;public int selectedSlot=-1;public string reason;public List<Candidate> candidates=new List<Candidate>();public double milliseconds;}
    public readonly Template[] templates;
    static float[] Identity()=>new float[]{1,0,0,0,1,0,0,0,1};
    static readonly float[] Norm={2f/95,0,-1,0,2f/215,-1,0,0,1},Denorm={47.5f,0,47.5f,0,107.5f,107.5f,0,0,1};
    public DoorPanelRound73ProfileRefiner(byte[] bank)
    {
        using(var s=new BinaryReader(new MemoryStream(bank,false)))
        {
            var header=System.Text.Encoding.ASCII.GetString(s.ReadBytes(8));if(header!="SZMP18\0\0"||s.ReadInt32()!=96||s.ReadInt32()!=216)throw new InvalidDataException("panel bank header");
            int count=s.ReadInt32();if(count<=0||count>16||s.ReadInt32()!=Samples)throw new InvalidDataException("panel bank shape");templates=new Template[count];
            for(int i=0;i<count;i++)templates[i]=new Template{source=s.ReadInt32(),patch=s.ReadBytes(96*216),descriptor=Floats(s,24*48),target=Floats(s,Samples),solve=Floats(s,Samples*8)};
            if(s.BaseStream.Position!=s.BaseStream.Length)throw new InvalidDataException("panel bank trailing bytes");
        }
    }
    static float[] Floats(BinaryReader s,int n){var a=new float[n];for(int i=0;i<n;i++){a[i]=s.ReadSingle();if(float.IsNaN(a[i])||float.IsInfinity(a[i]))throw new InvalidDataException("panel bank nonfinite");}return a;}
    static float[] Multiply(float[] a,float[] b){var c=new float[9];for(int y=0;y<3;y++)for(int x=0;x<3;x++){float v=0;for(int k=0;k<3;k++)v+=a[y*3+k]*b[k*3+x];c[y*3+x]=v;}return c;}
    static float[] Inverse(float[] m)
    {
        double a=m[0],b=m[1],c=m[2],d=m[3],e=m[4],f=m[5],g=m[6],h=m[7],i=m[8],det=a*(e*i-f*h)-b*(d*i-f*g)+c*(d*h-e*g);
        if(Math.Abs(det)<1e-12)return null;
        return new[]{(float)((e*i-f*h)/det),(float)((c*h-b*i)/det),(float)((b*f-c*e)/det),(float)((f*g-d*i)/det),(float)((a*i-c*g)/det),(float)((c*d-a*f)/det),(float)((d*h-e*g)/det),(float)((b*g-a*h)/det),(float)((a*e-b*d)/det)};
    }
    static double Dot(float[] a,float[] b){double v=0;for(int i=0;i<a.Length;i++)v+=(double)a[i]*b[i];return v;}
    static void CheckCurrent(Func<bool> current){if(current!=null&&!current())throw new OperationCanceledException("panel refinement superseded");}
    // Eight independent sums share one residual read. Each sum still visits
    // samples 0..14399 in exactly the old order; no approximate/vector reduction.
    static void SolveStepCore(float[] solve,float[] residual,float[] delta)
    {
        double a=0,b=0,c=0,d=0,e=0,f=0,g=0,h=0;
        for(int i=0;i<Samples;i++)
        {
            double r=residual[i];
            a+=(double)solve[i]*r;b+=(double)solve[Samples+i]*r;
            c+=(double)solve[2*Samples+i]*r;d+=(double)solve[3*Samples+i]*r;
            e+=(double)solve[4*Samples+i]*r;f+=(double)solve[5*Samples+i]*r;
            g+=(double)solve[6*Samples+i]*r;h+=(double)solve[7*Samples+i]*r;
        }
        delta[0]=(float)a;delta[1]=(float)b;delta[2]=(float)c;delta[3]=(float)d;
        delta[4]=(float)e;delta[5]=(float)f;delta[6]=(float)g;delta[7]=(float)h;
    }
    // WarpMask returns exact integer gray levels 0..255, stored without a redundant float conversion.
    // Compute each repeated subtraction/division once, retaining per-sample sum order.
    static float NormalizeCore(byte[] values,float[] target,float[] residual,double[] squares,float[] levels)
    {
        double sum=0;for(int i=0;i<Samples;i++)sum+=values[i];float mean=(float)(sum/Samples);
        for(int k=0;k<256;k++){double v=k-mean;squares[k]=v*v;}
        double variance=0;for(int i=0;i<Samples;i++)variance+=squares[values[i]];
        float std=Math.Max(1,(float)Math.Sqrt(variance/Samples));for(int k=0;k<256;k++)levels[k]=(k-mean)/std;
        double correlation=0;for(int i=0;i<Samples;i++){float normalized=levels[values[i]];residual[i]=normalized-target[i];correlation+=(double)normalized*target[i];}
        return (float)(correlation/Samples);
    }
    public static long warpTicks,normalizeTicks,solveTicks,prepareTicks;public static int warpCalls,normalizeCalls,solveCalls,prepareCalls,identityCalls;
    public static void ClearProfile(){warpTicks=normalizeTicks=solveTicks=prepareTicks=0;warpCalls=normalizeCalls=solveCalls=prepareCalls=identityCalls=0;}
    static long Stamp()=>System.Diagnostics.Stopwatch.GetTimestamp();
    static void ProfileWarp(byte[] patch,float[] m,byte[] values)
    {bool identity=m[0]==1&&m[1]==0&&m[2]==0&&m[3]==0&&m[4]==1&&m[5]==0&&m[6]==0&&m[7]==0&&m[8]==1;if(identity)identityCalls++;long start=Stamp();DoorPanelImage.WarpMask(patch,m,values);warpTicks+=Stamp()-start;warpCalls++;}
    static float Normalize(byte[] values,float[] target,float[] residual,double[] squares,float[] levels)
    {long start=Stamp();float r=NormalizeCore(values,target,residual,squares,levels);normalizeTicks+=Stamp()-start;normalizeCalls++;return r;}
    static void SolveStep(float[] solve,float[] residual,float[] delta)
    {long start=Stamp();SolveStepCore(solve,residual,delta);solveTicks+=Stamp()-start;solveCalls++;}
    static byte[] ProfilePrepare(byte[] rgba,int w,int h,Vector2[] q,out double[] m)
    {long start=Stamp();var r=DoorPanelImage.Prepare(rgba,w,h,q,out m);prepareTicks+=Stamp()-start;prepareCalls++;return r;}
    public Alignment Align(byte[] patch,int slot,Func<bool> current=null)
    {
        var template=templates[slot];var warp=Identity();var best=Identity();float bestScore=float.NegativeInfinity,last=-1;int count=0;var values=new byte[Samples];var residual=new float[Samples];var delta=new float[8];var squares=new double[256];var levels=new float[256];
        for(count=0;count<35;count++)
        {
            CheckCurrent(current);var pixel=Multiply(Multiply(Denorm,warp),Norm);ProfileWarp(patch,pixel,values);
            float cc=Normalize(values,template.target,residual,squares,levels);if(cc>bestScore){bestScore=cc;best=pixel;}
            if(count>3&&cc<last-.002f)break;
            SolveStep(template.solve,residual,delta);
            float largest=0;for(int j=0;j<8;j++)largest=Math.Max(largest,Math.Abs(delta[j]));
            if(float.IsNaN(largest)||float.IsInfinity(largest)||largest>.4f)break;
            var inverse=Inverse(new[]{1+delta[0],delta[1],delta[2],delta[3],1+delta[4],delta[5],delta[6],delta[7],1f});if(inverse==null)break;
            warp=Multiply(warp,inverse);float denominator=warp[8];if(Math.Abs(denominator)<1e-12)break;for(int i=0;i<9;i++)warp[i]/=denominator;
            if(count>2&&Math.Abs(cc-last)<.00002f)break;last=cc;
        }
        return new Alignment{cc=bestScore,warp=best,iterations=Math.Min(count+1,35)};
    }
    static double Area(Vector2[] q){double a=0;for(int i=0;i<4;i++)a+=(double)q[i].x*q[(i+1)%4].y-(double)q[i].y*q[(i+1)%4].x;return Math.Abs(a)*.5;}
    static Vector2[] Corners(double[] source,float[] warp)
    {
        var m=new double[9];for(int y=0;y<3;y++)for(int x=0;x<3;x++)for(int k=0;k<3;k++)m[y*3+x]+=source[y*3+k]*warp[k*3+x];var q=new Vector2[4];
        for(int i=0;i<4;i++){double x=DoorPanelImage.Canonical[i].x,y=DoorPanelImage.Canonical[i].y,z=m[6]*x+m[7]*y+m[8];q[i]=new Vector2((float)((m[0]*x+m[1]*y+m[2])/z),(float)((m[3]*x+m[4]*y+m[5])/z));}return q;
    }
    public Result Refine(byte[] rgba,int width,int height,Vector2[] quad,Func<bool> current=null)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();CheckCurrent(current);var result=new Result{corners=(Vector2[])quad.Clone(),reason="localization_texture_uncertain"};
        var patch=ProfilePrepare(rgba,width,height,quad,out var mapping);var descriptor=DoorPanelImage.Descriptor(patch);var similarity=new float[templates.Length];var sources=new List<int>();
        for(int i=0;i<templates.Length;i++){similarity[i]=(float)Dot(templates[i].descriptor,descriptor);if(!sources.Contains(templates[i].source))sources.Add(templates[i].source);}
        float faceWidth=Math.Min(Vector2.Distance(quad[1],quad[0]),Vector2.Distance(quad[2],quad[3]));float faceHeight=Math.Max(Vector2.Distance(quad[3],quad[0]),Vector2.Distance(quad[2],quad[1]));
        foreach(int source in sources)
        {
            var order=new List<int>();for(int i=0;i<templates.Length;i++)if(templates[i].source==source)order.Add(i);order.Sort((a,b)=>{int c=similarity[b].CompareTo(similarity[a]);return c!=0?c:a.CompareTo(b);});
            for(int j=0;j<Math.Min(2,order.Count);j++)
            {
                CheckCurrent(current);int slot=order[j];var aligned=Align(patch,slot,current);var points=Corners(mapping,aligned.warp);float shift=0;for(int i=0;i<4;i++)shift=Math.Max(shift,Vector2.Distance(points[i],quad[i]));double area=Area(points)/Math.Max(Area(quad),1);
                var candidate=new Candidate{slot=slot,source=source,corners=points,cc=aligned.cc,initialSimilarity=similarity[slot],iterations=aligned.iterations,maxShift=shift,
                    geometryValid=aligned.cc>=.70f&&DoorLeafCandidateMath.ValidQuad(points,width,height)&&shift<=Math.Max(8,faceWidth*.18f)&&area>.8&&area<1.25};
                result.candidates.Add(candidate);if(!candidate.geometryValid)continue;
                var warped=ProfilePrepare(rgba,width,height,points,out _);var reference=templates[slot].patch;
                var scores=new[]{DoorPanelImage.Correlation(reference,warped,8,18,88,80),DoorPanelImage.Correlation(reference,warped,8,80,88,145),DoorPanelImage.Correlation(reference,warped,8,145,88,198),DoorPanelImage.Correlation(reference,warped,0,20,16,196),DoorPanelImage.Correlation(reference,warped,80,20,96,196)};
                candidate.regionScores=scores;candidate.regionValid=Math.Min(scores[0],Math.Min(scores[1],scores[2]))>=.60f&&Math.Min(scores[3],scores[4])>=.25f;
                candidate.selectionScore=.5f*((scores[0]+scores[1]+scores[2])/3)+.5f*((scores[3]+scores[4])/2);
            }
        }
        var valid=result.candidates.FindAll(c=>c.regionValid);valid.Sort((a,b)=>b.selectionScore.CompareTo(a.selectionScore));
        if(valid.Count>1){float separation=0;for(int k=0;k<4;k++)separation=Math.Max(separation,Vector2.Distance(valid[0].corners[k],valid[1].corners[k]));result.ambiguous=separation>Math.Max(3,Math.Min(8,faceHeight*.01f))&&valid[0].selectionScore-valid[1].selectionScore<.08f;}
        if(valid.Count>0&&!result.ambiguous){result.accepted=true;result.selectedSlot=valid[0].slot;result.corners=(Vector2[])valid[0].corners.Clone();result.reason="single_reference_face_and_rims_agree";}
        CheckCurrent(current);result.milliseconds=watch.Elapsed.TotalMilliseconds;return result;
    }
}
