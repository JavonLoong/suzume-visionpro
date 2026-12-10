package com.suzume.door;

import android.media.*;
import android.graphics.Bitmap;
import java.nio.ByteBuffer;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.TimeUnit;

/** Encodes incoming live frames directly to MP4, without writing PNGs or inventing frames. */
public final class DoorVideoWriter {
    private final String path;
    private final int width,height;
    private final ArrayBlockingQueue<Frame> queue=new ArrayBlockingQueue<>(2);
    private volatile boolean accepting=true,done=false;
    private volatile String error="";
    private volatile int submitted=0,dropped=0,written=0;
    private Thread worker;
    private MediaCodec codec;
    private MediaMuxer muxer;
    private int track=-1;
    private boolean muxing=false;
    private long lastPts=-1;
    private static final class Frame {
        final byte[] rgba; final long pts;
        Frame(byte[] b,long t){rgba=b;pts=t;}
    }
    public DoorVideoWriter(String file,int w,int h) {
        if(w<2||h<2||(w&1)!=0||(h&1)!=0)throw new IllegalArgumentException("even video dimensions required");
        path=file;width=w;height=h;
        worker=new Thread(this::encode,"DoorVideoEncoder");worker.start();
    }
    public synchronized boolean offer(byte[] rgba,long microseconds) {
        if(!accepting||done||!error.isEmpty()||rgba==null||rgba.length!=width*height*4)return false;
        if(microseconds<0||microseconds<=lastPts)return false;
        // JNI gives this call a distinct Java array; retain it only while queued.
        if(!queue.offer(new Frame(rgba,microseconds))){dropped++;return false;}
        lastPts=microseconds;submitted++;return true;
    }
    public String getError(){return error;}
    public int getWritten(){return written;}
    public int getDropped(){return dropped;}
    public boolean isDone(){return done;}
    public void finish() throws InterruptedException {
        accepting=false;worker.join(8000);
        if(worker.isAlive()){error="video finalization timed out";worker.interrupt();}
    }
    public static byte[] rgbaToI420(byte[] rgba,int w,int h) {
        if(w<2||h<2||(w&1)!=0||(h&1)!=0||rgba.length!=w*h*4)throw new IllegalArgumentException("RGBA dimensions");
        int n=w*h;byte[] yuv=new byte[n*3/2];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
            int i=(y*w+x)*4,r=rgba[i]&255,g=rgba[i+1]&255,b=rgba[i+2]&255;
            yuv[y*w+x]=(byte)clamp(((66*r+129*g+25*b+128)>>8)+16);
        }
        for(int y=0;y<h;y+=2)for(int x=0;x<w;x+=2) {
            int r=0,g=0,b=0;
            for(int dy=0;dy<2;dy++)for(int dx=0;dx<2;dx++){int i=((y+dy)*w+x+dx)*4;r+=rgba[i]&255;g+=rgba[i+1]&255;b+=rgba[i+2]&255;}
            r=(r+2)/4;g=(g+2)/4;b=(b+2)/4;int at=(y/2)*(w/2)+x/2;
            yuv[n+at]=(byte)clamp(((-38*r-74*g+112*b+128)>>8)+128);
            yuv[n+n/4+at]=(byte)clamp(((112*r-94*g-18*b+128)>>8)+128);
        }
        return yuv;
    }
    private static int clamp(int v){return Math.max(0,Math.min(255,v));}
    private void fillImage(Image image,byte[] rgba) {
        byte[] yuv=rgbaToI420(rgba,width,height);Image.Plane[] planes=image.getPlanes();
        for(int p=0;p<3;p++) {
            int w=p==0?width:width/2,h=p==0?height:height/2,offset=p==0?0:(p==1?width*height:width*height*5/4);
            ByteBuffer b=planes[p].getBuffer();int start=b.position(),row=planes[p].getRowStride(),pixel=planes[p].getPixelStride();
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)b.put(start+y*row+x*pixel,yuv[offset+y*w+x]);
        }
    }
    private boolean drain(long wait) {
        MediaCodec.BufferInfo info=new MediaCodec.BufferInfo();
        for(;;) {
            int index=codec.dequeueOutputBuffer(info,wait);wait=0;
            if(index==MediaCodec.INFO_TRY_AGAIN_LATER)return false;
            if(index==MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                if(muxing)throw new IllegalStateException("encoder format changed twice");
                track=muxer.addTrack(codec.getOutputFormat());muxer.start();muxing=true;continue;
            }
            if(index<0)continue;
            ByteBuffer b=codec.getOutputBuffer(index);
            if((info.flags&MediaCodec.BUFFER_FLAG_CODEC_CONFIG)!=0)info.size=0;
            if(info.size>0){if(!muxing)throw new IllegalStateException("missing muxer track");b.position(info.offset);b.limit(info.offset+info.size);muxer.writeSampleData(track,b,info);written++;}
            boolean eos=(info.flags&MediaCodec.BUFFER_FLAG_END_OF_STREAM)!=0;codec.releaseOutputBuffer(index,false);if(eos)return true;
        }
    }
    private void encode() {
        try {
            MediaFormat format=MediaFormat.createVideoFormat("video/avc",width,height);
            format.setInteger(MediaFormat.KEY_COLOR_FORMAT,MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible);
            format.setInteger(MediaFormat.KEY_BIT_RATE,2500000);format.setInteger(MediaFormat.KEY_FRAME_RATE,15);format.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL,1);
            codec=MediaCodec.createEncoderByType("video/avc");codec.configure(format,null,null,MediaCodec.CONFIGURE_FLAG_ENCODE);codec.start();
            muxer=new MediaMuxer(path,MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
            while(accepting||!queue.isEmpty()) {
                Frame f=queue.poll(50,TimeUnit.MILLISECONDS);if(f==null){drain(0);continue;}
                int index=-1;long deadline=System.nanoTime()+1000000000L;
                while(index<0&&System.nanoTime()<deadline){index=codec.dequeueInputBuffer(10000);if(index<0)drain(0);}
                if(index<0)throw new IllegalStateException("encoder input stalled");
                Image image=codec.getInputImage(index);if(image==null)throw new IllegalStateException("encoder has no flexible YUV image input");
                fillImage(image,f.rgba);image.close();codec.queueInputBuffer(index,0,width*height*3/2,f.pts,0);drain(0);
            }
            int input=codec.dequeueInputBuffer(1000000);if(input<0)throw new IllegalStateException("cannot finalize encoder");
            codec.queueInputBuffer(input,0,0,Math.max(0,lastPts+1),MediaCodec.BUFFER_FLAG_END_OF_STREAM);
            long deadline=System.nanoTime()+3000000000L;boolean eos=false;
            while(!eos&&System.nanoTime()<deadline)eos=drain(10000);
            if(!eos)throw new IllegalStateException("encoder end-of-stream missing");
            if(written<2)throw new IllegalStateException("video contains fewer than two frames");
        } catch(Exception e){error=e.toString();}
        finally {
            accepting=false;queue.clear();
            if(codec!=null){try{codec.stop();}catch(Exception ignored){}try{codec.release();}catch(Exception ignored){}}
            if(muxer!=null){try{if(muxing)muxer.stop();}catch(Exception e){if(error.isEmpty())error=e.toString();}try{muxer.release();}catch(Exception ignored){}}
            done=true;
        }
    }
    /** Container, timestamps and first/last frame decode validation, not merely file size. */
    public static String validate(String path) {
        MediaExtractor ex=new MediaExtractor();MediaMetadataRetriever retriever=new MediaMetadataRetriever();
        try {
            ex.setDataSource(path);int track=-1;
            for(int i=0;i<ex.getTrackCount();i++)if(ex.getTrackFormat(i).getString(MediaFormat.KEY_MIME).startsWith("video/")){track=i;break;}
            if(track<0)return "no video track";ex.selectTrack(track);int count=0;long first=-1,last=-1;
            do {long pts=ex.getSampleTime();if(pts<0)break;if(first<0)first=pts;if(pts<last)return "non-monotonic video timestamps";last=pts;count++;}while(ex.advance());
            if(count<2||last<=first)return "video has no advancing frames";
            retriever.setDataSource(path);
            Bitmap a=retriever.getFrameAtTime(first,MediaMetadataRetriever.OPTION_CLOSEST),b=retriever.getFrameAtTime(last,MediaMetadataRetriever.OPTION_CLOSEST);
            boolean decoded=a!=null&&b!=null;if(a!=null)a.recycle();if(b!=null)b.recycle();return decoded?"":"first or last video frame cannot decode";
        }catch(Exception e){return e.toString();}finally{ex.release();try{retriever.release();}catch(Exception ignored){}}
    }
}
