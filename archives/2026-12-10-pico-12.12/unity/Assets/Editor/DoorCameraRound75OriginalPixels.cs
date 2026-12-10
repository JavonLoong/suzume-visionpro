public static class DoorCameraRound75OriginalPixels
{
    public static void CopyFramePixels(byte[] pixels,int width,int height,int stride,int step,DoorCameraFrame frame,bool color)
    {
            if (frame.gray == null || frame.gray.Length != width * height) frame.gray = new byte[width * height];
            for (int y = 0; y < height; y++)
            {
                int source = y * stride, target = y * width;
                for (int x = 0; x < width; x++, source += step)
                    frame.gray[target + x] = (byte)((pixels[source] * 77 + pixels[source + 1] * 150 + pixels[source + 2] * 29) >> 8);
            }
            if(color) {
                if(frame.rgba==null||frame.rgba.Length!=width*height*4)frame.rgba=new byte[width*height*4];
                for(int y=0;y<height;y++)for(int x=0;x<width;x++) {
                    int src=y*stride+x*step,dst=(y*width+x)*4;
                    frame.rgba[dst]=pixels[src];frame.rgba[dst+1]=pixels[src+1];frame.rgba[dst+2]=pixels[src+2];frame.rgba[dst+3]=255;
                }
            }
    }
}
