public static class DoorCameraRound75CandidatePixels
{
    public static void CopyFramePixels(byte[] pixels,int width,int height,int stride,int step,DoorCameraFrame frame,bool color)
    {
        if(frame.gray==null||frame.gray.Length!=width*height)frame.gray=new byte[width*height];
        if(color)
        {
            if(frame.rgba==null||frame.rgba.Length!=width*height*4)frame.rgba=new byte[width*height*4];
            var gray=frame.gray;var rgba=frame.rgba;
            for(int y=0;y<height;y++)
            {
                int source=y*stride,target=y*width,destination=target*4;
                for(int x=0;x<width;x++,source+=step,target++,destination+=4)
                {
                    byte r=pixels[source],g=pixels[source+1],b=pixels[source+2];
                    gray[target]=(byte)((r*77+g*150+b*29)>>8);
                    rgba[destination]=r;rgba[destination+1]=g;rgba[destination+2]=b;rgba[destination+3]=255;
                }
            }
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                int source = y * stride, target = y * width;
                for (int x = 0; x < width; x++, source += step)
                    frame.gray[target + x] = (byte)((pixels[source] * 77 + pixels[source + 1] * 150 + pixels[source + 2] * 29) >> 8);
            }

        }
    }
}
