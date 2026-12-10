using System;
using System.Collections.Generic;
using UnityEngine;

// Small blades and leaf silhouettes share one mesh. Fixed seeds keep the planting stable
// across chapter changes without per-frame allocations or hundreds of scene objects.
public static class StoryGroundDetail
{
    sealed class Batch
    {
        public readonly List<Vector3> v=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<Color> colors=new List<Color>();
        readonly List<int> indices=new List<int>();
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color bottom,Color top,float wind0,float wind1)
        {
            int n=v.Count;v.AddRange(new[]{a,b,c,d});
            uv.AddRange(new[]{new Vector2(0,wind0),new Vector2(1,wind0),new Vector2(1,wind1),new Vector2(0,wind1)});
            colors.AddRange(new[]{bottom,bottom,top,top});indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        public Mesh Finish(string name)
        {
            var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            var bounds=mesh.bounds;bounds.Expand(.14f);mesh.bounds=bounds;return mesh;
        }
        public void Box(Vector3 center,Vector3 size,Color color)
        {
            var h=size*.5f;var p=new Vector3[8];
            for(int i=0;i<8;i++)p[i]=center+new Vector3((i&1)==0?-h.x:h.x,(i&2)==0?-h.y:h.y,(i&4)==0?-h.z:h.z);
            int[] faces={0,2,3,1,4,5,7,6,0,4,6,2,1,3,7,5,0,1,5,4,2,6,7,3};
            for(int i=0;i<faces.Length;i+=4)Quad(p[faces[i]],p[faces[i+1]],p[faces[i+2]],p[faces[i+3]],color,color,0,0);
        }
    }
    static float R(System.Random r,float min,float max)=>min+(float)r.NextDouble()*(max-min);
    public static float GroundHeight(float x,float z)
    {
        float edge=Mathf.SmoothStep(0,1,Mathf.Clamp01((Mathf.Abs(x)-3.3f)/3.8f));
        float far=Mathf.SmoothStep(0,1,Mathf.Clamp01((-z-8.2f)/9));
        return Mathf.Max(edge,far)*(.13f+.27f*Mathf.Pow(Mathf.Sin(x*.21f+z*.13f),2)+.18f*Mathf.Pow(Mathf.Sin(z*.27f-x*.12f),2));
    }
    public static Mesh Grass(bool campus)
    {
        var r=new System.Random(campus?1911:2022);var b=new Batch();
        int count=campus?1050:1550;
        for(int i=0;i<count;i++)
        {
            float side=i%2==0?-1:1;
            float x=side*R(r,campus?2.15f:2.88f,campus?(i%3==0?5:10):11);
            float z=R(r,campus?-31:-26,1.8f);
            if(campus&&z>-8.9f&&z<-5.1f)continue; // Cross-path and gate footing stay clear.
            if(campus&&Mathf.Abs(x)<3.7f&&((z>-4.3f&&z<-2.4f)||(z>-5.6f&&z<-3.9f)))continue;
            float patch=(Mathf.Sin(x*2.1f+z*.4f)+Mathf.Cos(z*1.7f-x*.65f))*.5f;
            if(patch<-.16f&&i%4!=0)continue;
            float h=campus?R(r,.07f,.19f):R(r,.15f,.44f);
            Color color=campus?Color.Lerp(new Color(.24f,.32f,.105f),new Color(.40f,.50f,.21f),R(r,0,1)):
                Color.Lerp(new Color(.13f,.22f,.12f),new Color(.36f,.40f,.19f),R(r,0,1));
            int blades=campus?5:7;
            for(int blade=0;blade<blades;blade++)
            {
                float angle=R(r,0,Mathf.PI*2),height=h*R(r,.6f,1.25f),width=R(r,.008f,.019f);
                var root=new Vector3(x+R(r,-.09f,.09f),.002f+(campus?0:GroundHeight(x,z)),z+R(r,-.09f,.09f));
                var across=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*width;
                var lean=new Vector3(-Mathf.Sin(angle),0,Mathf.Cos(angle))*height*R(r,.22f,.6f);
                for(int seg=0;seg<3;seg++)
                {
                    float t0=seg/3f,t1=(seg+1)/3f;
                    Vector3 a=root+Vector3.up*height*t0+lean*t0*t0,c=root+Vector3.up*height*t1+lean*t1*t1;
                    b.Quad(a-across*(1-t0),a+across*(1-t0),c+across*(1-t1),c-across*(1-t1),color*Mathf.Lerp(.58f,1,t0),color*Mathf.Lerp(.58f,1,t1),t0,t1);
                }
            }
        }
        return b.Finish(campus?"CampusGrassClusters":"MemoryBankGrasses");
    }
    public static Mesh Leaves()
    {
        var r=new System.Random(1946);var b=new Batch();
        for(int i=0;i<410;i++)
        {
            float x=R(r,-5.5f,5.5f),z=R(r,-15,1.7f);
            if(Mathf.Abs(x)<.7f&&i%5!=0)continue;
            if(z<-5.1f&&z>-8.9f&&Mathf.Abs(x)>1)continue;
            // The path sits above the lawn. Leaves rest on its actual surface.
            float y=Mathf.Abs(x)<2.05f?.021f:.005f;
            var p=new Vector3(x,y,z);float a=R(r,0,6.283f),len=R(r,.03f,.075f);
            var along=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*len;
            var across=new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a))*len*.46f;
            Color c=Color.Lerp(new Color(.29f,.13f,.035f),new Color(.60f,.38f,.10f),R(r,0,1));
            var ridge=p+Vector3.up*.009f;
            b.Quad(p-along,p-across,ridge,p+along,c*.8f,c,0,0);
            b.Quad(p-along,ridge,p+across,p+along,c,c*.7f,0,0);
        }
        return b.Finish("CampusFallenLeaves");
    }
    public static Mesh DoorReverse()
    {
        var b=new Batch();Color paint=new Color(.63f,.72f,.68f),inner=new Color(.53f,.63f,.60f);
        foreach(float x in new[]{.055f,1.085f})b.Box(new Vector3(x,1.22f,-.052f),new Vector3(.10f,2.40f,.042f),paint);
        foreach(float y in new[]{.10f,.87f,2.34f})b.Box(new Vector3(.57f,y,-.052f),new Vector3(1.10f,.11f,.042f),paint);
        foreach(var panel in new[]{new Vector2(1.62f,1.28f),new Vector2(.46f,.59f)})
        {
            foreach(float x in new[]{.17f,.97f})b.Box(new Vector3(x,panel.x,-.048f),new Vector3(.026f,panel.y,.025f),inner);
            foreach(float y in new[]{panel.x-panel.y/2,panel.x+panel.y/2})b.Box(new Vector3(.57f,y,-.048f),new Vector3(.82f,.026f,.025f),inner);
        }
        var brass=new Color(.36f,.27f,.12f);
        b.Box(new Vector3(1,1.12f,-.077f),new Vector3(.065f,.18f,.015f),brass);
        b.Box(new Vector3(1,1.18f,-.12f),new Vector3(.028f,.028f,.08f),brass);
        b.Box(new Vector3(.95f,1.18f,-.157f),new Vector3(.12f,.028f,.028f),brass);
        return b.Finish("DoorReverseMouldings");
    }
}
