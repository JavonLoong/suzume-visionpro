using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Unity.Barracuda
{
    public partial class BurstCPUOps
    {
        // ONNX Resize imports as Resample2D, including many exact 2x resizes.
        // Preserve ReferenceCPUOps' sampling rules, but keep the tensor in the
        // fenced job chain instead of forcing prior convolution jobs to finish here.
        public override Tensor Resample2D(Tensor X, int[] size, bool bilinear)
        {
            if(X.dataType!=DataType.Float || !X.shape.Is4D() || size==null || size.Length!=2
                || size[0]<1 || size[1]<1 || X.width<1 || X.height<1)
                return base.Resample2D(X,size,bilinear);
            var O=NewOutputTensor(X.dataType,new TensorShape(X.batch,size[1],size[0],X.channels));
            var job=new DoorResampleJob {
                channels=X.channels,sourceWidth=X.width,sourceHeight=X.height,
                targetWidth=O.width,targetHeight=O.height,
                scaleX=O.width/(float)X.width,scaleY=O.height/(float)X.height,bilinear=bilinear
            };
            job.ScheduleXO(Pin(X),Pin(O,uploadCache:false),O.batch*O.height*O.width,64);
            return O;
        }

        [BurstCompile(FloatMode=FloatMode.Strict,FloatPrecision=FloatPrecision.Standard,OptimizeFor=OptimizeFor.Performance)]
        unsafe struct DoorResampleJob:IJobParallelFor,IJobResourceDeclarationXO
        {
            public ReadOnlyMemResource X {get;set;}
            public ReadWriteMemResource O {get;set;}
            public int channels,sourceWidth,sourceHeight,targetWidth,targetHeight;
            public float scaleX,scaleY;
            public bool bilinear;
            public void Execute(int pixel)
            {
                int x=pixel%targetWidth,by=pixel/targetWidth,y=by%targetHeight,b=by/targetHeight;
                int dst=pixel*channels;
                if(!bilinear)
                {
                    int sx=math.clamp((int)math.floor(x/scaleX),0,sourceWidth-1);
                    int sy=math.clamp((int)math.floor(y/scaleY),0,sourceHeight-1);
                    int src=((b*sourceHeight+sy)*sourceWidth+sx)*channels;
                    for(int c=0;c<channels;c++)O.ptrfloat[dst+c]=X.ptrfloat[src+c];
                    return;
                }
                float px=(x+.5f)/scaleX-.5f,py=(y+.5f)/scaleY-.5f;
                float floorX=math.floor(px),floorY=math.floor(py),tx=px-floorX,ty=py-floorY;
                int x0=math.clamp((int)floorX,0,sourceWidth-1),x1=math.clamp((int)floorX+1,0,sourceWidth-1);
                int y0=math.clamp((int)floorY,0,sourceHeight-1),y1=math.clamp((int)floorY+1,0,sourceHeight-1);
                int row0=(b*sourceHeight+y0)*sourceWidth,row1=(b*sourceHeight+y1)*sourceWidth;
                int p00=(row0+x0)*channels,p01=(row1+x0)*channels,p10=(row0+x1)*channels,p11=(row1+x1)*channels;
                for(int c=0;c<channels;c++)O.ptrfloat[dst+c]=
                    X.ptrfloat[p00+c]*(1-tx)*(1-ty)+X.ptrfloat[p01+c]*(1-tx)*ty+
                    X.ptrfloat[p10+c]*tx*(1-ty)+X.ptrfloat[p11+c]*tx*ty;
            }
        }
    }
}
