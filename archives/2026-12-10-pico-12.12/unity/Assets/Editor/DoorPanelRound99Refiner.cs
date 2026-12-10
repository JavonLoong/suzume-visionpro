using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

// Pure managed port of P13 inverse-compositional face/rim refinement.
// Used by explicit one-shot leaf placement after replay parity checks.
// No ECC ambiguity fallback yet; physical/PICO accuracy remains unverified.
// This never changes detection availability, establishes a hinge, or sets a world anchor.
public sealed class DoorPanelRound99Refiner
{
    public const int Samples=14400;
    public sealed class Template{public int source;public byte[] patch;public float[] descriptor,target,solve;}
    [Serializable] public class Alignment{public float cc;public float[] warp;public int iterations;}
    [Serializable] public class Candidate{public int slot,source,iterations;public float cc,initialSimilarity,maxShift,selectionScore;public Vector2[] corners;public bool geometryValid,regionValid;public float[] regionScores;}
    [Serializable] public class Result{public Vector2[] corners;public bool accepted,ambiguous,precisionVerified=false,crossSourceConsensusRequired=false;public bool boundaryAttempted,boundaryApplied;public string boundaryReason;public double boundaryMilliseconds,boundaryMaximumSliceMilliseconds;public int selectedSlot=-1;public string reason;public List<Candidate> candidates=new List<Candidate>();public double milliseconds;}
    public readonly Template[] templates;
    static float[] Identity()=>new float[]{1,0,0,0,1,0,0,0,1};
    static readonly float[] Norm={2f/95,0,-1,0,2f/215,-1,0,0,1},Denorm={47.5f,0,47.5f,0,107.5f,107.5f,0,0,1};
    public DoorPanelRound99Refiner(byte[] bank)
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
    // All scratch matrices belong to one Align call. No shared mutable state.
    // Keep the original element and addition order; output must not alias inputs.
    static void MultiplyInto(float[] a,float[] b,float[] c)
    {for(int y=0;y<3;y++)for(int x=0;x<3;x++){float v=0;for(int k=0;k<3;k++)v+=a[y*3+k]*b[k*3+x];c[y*3+x]=v;}}
    static bool InverseInto(float[] m,float[] output)
    {
        double a=m[0],b=m[1],c=m[2],d=m[3],e=m[4],f=m[5],g=m[6],h=m[7],i=m[8],det=a*(e*i-f*h)-b*(d*i-f*g)+c*(d*h-e*g);
        if(Math.Abs(det)<1e-12)return false;
        output[0]=(float)((e*i-f*h)/det);output[1]=(float)((c*h-b*i)/det);output[2]=(float)((b*f-c*e)/det);
        output[3]=(float)((f*g-d*i)/det);output[4]=(float)((a*i-c*g)/det);output[5]=(float)((c*d-a*f)/det);
        output[6]=(float)((d*h-e*g)/det);output[7]=(float)((b*g-a*h)/det);output[8]=(float)((a*e-b*d)/det);return true;
    }
    static double Dot(float[] a,float[] b){double v=0;for(int i=0;i<a.Length;i++)v+=(double)a[i]*b[i];return v;}
    static void CheckCurrent(Func<bool> current){if(current!=null&&!current())throw new OperationCanceledException("panel refinement superseded");}
    // Byte sums are exact integers (maximum 3,672,000). Preserve the original
    // variance/correlation/solver addition order and float residual rounding.
    // Computing the solver sums here avoids storing and rereading 14,400 residuals.
    static float NormalizeAndSolve(byte[] values,float[] target,float[] solve,float[] delta,double[] squares,float[] levels,int sum)
    {
        float mean=(float)((double)sum/Samples);
        for(int k=0;k<256;k++){double v=k-mean;squares[k]=v*v;}
        double variance=0;for(int i=0;i<Samples;i++)variance+=squares[values[i]];
        float std=Math.Max(1,(float)Math.Sqrt(variance/Samples));for(int k=0;k<256;k++)levels[k]=(k-mean)/std;
        double correlation=0,a=0,b=0,c=0,d=0,e=0,f=0,g=0,h=0;
        for(int i=0;i<Samples;i++)
        {
            float normalized=levels[values[i]],t=target[i];
            // Array storage forces the same float rounding as the old residual buffer,
            // including Mono runtimes that keep local expressions at extra precision.
            delta[0]=normalized-t;double r=delta[0];
            correlation+=(double)normalized*t;
            a+=(double)solve[i]*r;b+=(double)solve[Samples+i]*r;
            c+=(double)solve[2*Samples+i]*r;d+=(double)solve[3*Samples+i]*r;
            e+=(double)solve[4*Samples+i]*r;f+=(double)solve[5*Samples+i]*r;
            g+=(double)solve[6*Samples+i]*r;h+=(double)solve[7*Samples+i]*r;
        }
        delta[0]=(float)a;delta[1]=(float)b;delta[2]=(float)c;delta[3]=(float)d;
        delta[4]=(float)e;delta[5]=(float)f;delta[6]=(float)g;delta[7]=(float)h;
        return (float)(correlation/Samples);
    }
    sealed class Workspace
    {
        public readonly byte[] values=new byte[Samples];
        public readonly float[] delta=new float[8],levels=new float[256];
        public readonly double[] squares=new double[256];
        public readonly float[] warp=new float[9],intermediate=new float[9],pixel=new float[9],increment=new float[9],inverse=new float[9],next=new float[9];
    }
    public Alignment Align(byte[] patch,int slot,Func<bool> current=null)
    {return Align(patch,slot,new Workspace(),current);}
    Alignment Align(byte[] patch,int slot,Workspace scratch,Func<bool> current)
    {
        var template=templates[slot];var warp=scratch.warp;Array.Clear(warp,0,9);warp[0]=warp[4]=warp[8]=1;
        // Returned best matrix is independent of the reused scratch workspace.
        var best=Identity();float bestScore=float.NegativeInfinity,last=-1;int count=0;
        var values=scratch.values;var delta=scratch.delta;var squares=scratch.squares;var levels=scratch.levels;
        var intermediate=scratch.intermediate;var pixel=scratch.pixel;var increment=scratch.increment;var inverse=scratch.inverse;var next=scratch.next;
        for(count=0;count<35;count++)
        {
            CheckCurrent(current);MultiplyInto(Denorm,warp,intermediate);MultiplyInto(intermediate,Norm,pixel);int sum=DoorPanelRound99Image.WarpMaskAndSum(patch,pixel,values);
            float cc=NormalizeAndSolve(values,template.target,template.solve,delta,squares,levels,sum);if(cc>bestScore){bestScore=cc;Array.Copy(pixel,best,9);}
            if(count>3&&cc<last-.002f)break;
            float largest=0;for(int j=0;j<8;j++)largest=Math.Max(largest,Math.Abs(delta[j]));
            if(float.IsNaN(largest)||float.IsInfinity(largest)||largest>.4f)break;
            increment[0]=1+delta[0];increment[1]=delta[1];increment[2]=delta[2];increment[3]=delta[3];increment[4]=1+delta[4];increment[5]=delta[5];increment[6]=delta[6];increment[7]=delta[7];increment[8]=1f;
            if(!InverseInto(increment,inverse))break;
            MultiplyInto(warp,inverse,next);var previous=warp;warp=next;next=previous;float denominator=warp[8];if(Math.Abs(denominator)<1e-12)break;for(int i=0;i<9;i++)warp[i]/=denominator;
            if(count>2&&Math.Abs(cc-last)<.00002f)break;last=cc;
        }
        return new Alignment{cc=bestScore,warp=best,iterations=Math.Min(count+1,35)};
    }
    static double Area(Vector2[] q){double a=0;for(int i=0;i<4;i++)a+=(double)q[i].x*q[(i+1)%4].y-(double)q[i].y*q[(i+1)%4].x;return Math.Abs(a)*.5;}
    static Vector2[] Corners(double[] source,float[] warp)
    {
        var m=new double[9];for(int y=0;y<3;y++)for(int x=0;x<3;x++)for(int k=0;k<3;k++)m[y*3+x]+=source[y*3+k]*warp[k*3+x];var q=new Vector2[4];
        for(int i=0;i<4;i++){double x=DoorPanelRound99Image.Canonical[i].x,y=DoorPanelRound99Image.Canonical[i].y,z=m[6]*x+m[7]*y+m[8];q[i]=new Vector2((float)((m[0]*x+m[1]*y+m[2])/z),(float)((m[3]*x+m[4]*y+m[5])/z));}return q;
    }
    public Result Refine(byte[] rgba,int width,int height,Vector2[] quad,Func<bool> current=null)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();CheckCurrent(current);var result=new Result{corners=(Vector2[])quad.Clone(),reason="localization_texture_uncertain"};
        var imageScratch=new DoorPanelRound99Image.PreparationWorkspace(true);var patch=DoorPanelRound99Image.Prepare(rgba,width,height,quad,out var mapping,imageScratch);var descriptor=DoorPanelRound99Image.Descriptor(patch);var similarity=new float[templates.Length];var sources=new List<int>();
        for(int i=0;i<templates.Length;i++){similarity[i]=(float)Dot(templates[i].descriptor,descriptor);if(!sources.Contains(templates[i].source))sources.Add(templates[i].source);}
        float faceWidth=Math.Min(Vector2.Distance(quad[1],quad[0]),Vector2.Distance(quad[2],quad[3]));float faceHeight=Math.Max(Vector2.Distance(quad[3],quad[0]),Vector2.Distance(quad[2],quad[1]));
        var scratch=new Workspace();
        foreach(int source in sources)
        {
            var order=new List<int>();for(int i=0;i<templates.Length;i++)if(templates[i].source==source)order.Add(i);order.Sort((a,b)=>{int c=similarity[b].CompareTo(similarity[a]);return c!=0?c:a.CompareTo(b);});
            for(int j=0;j<Math.Min(2,order.Count);j++)
            {
                CheckCurrent(current);int slot=order[j];var aligned=Align(patch,slot,scratch,current);var points=Corners(mapping,aligned.warp);float shift=0;for(int i=0;i<4;i++)shift=Math.Max(shift,Vector2.Distance(points[i],quad[i]));double area=Area(points)/Math.Max(Area(quad),1);
                var candidate=new Candidate{slot=slot,source=source,corners=points,cc=aligned.cc,initialSimilarity=similarity[slot],iterations=aligned.iterations,maxShift=shift,
                    geometryValid=aligned.cc>=.70f&&DoorLeafCandidateMath.ValidQuad(points,width,height)&&shift<=Math.Max(8,faceWidth*.18f)&&area>.8&&area<1.25};
                result.candidates.Add(candidate);if(!candidate.geometryValid)continue;
                var warped=DoorPanelRound99Image.Prepare(rgba,width,height,points,out _,imageScratch);var reference=templates[slot].patch;
                var scores=new[]{DoorPanelRound99Image.Correlation(reference,warped,8,18,88,80),DoorPanelRound99Image.Correlation(reference,warped,8,80,88,145),DoorPanelRound99Image.Correlation(reference,warped,8,145,88,198),DoorPanelRound99Image.Correlation(reference,warped,0,20,16,196),DoorPanelRound99Image.Correlation(reference,warped,80,20,96,196)};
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
