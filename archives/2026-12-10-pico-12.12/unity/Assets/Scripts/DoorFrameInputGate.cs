using UnityEngine;

public sealed class DoorFrameRepeatGate
{
    bool armed,active;
    int direction;
    float next,started,last;
    public void Reset(){armed=false;active=false;direction=0;next=started=last=0;}
    public int Step(bool enabled,int requested,float now,int maximum=10)
    {
        if(!enabled||!DoorFrameAdjustment.Finite(now)){Reset();return 0;}
        if(requested==0){armed=true;active=false;direction=0;last=now;return 0;}
        if(!armed)return 0;
        bool first=!active||requested!=direction||now<last||now-last>.5f;
        last=now;
        if(first){active=true;direction=requested;started=now;next=now+.35f;return direction;}
        if(now<next)return 0;
        next=now+.10f;
        float held=now-started;
        int amount=held>=2.5f?10:held>=1.5f?5:held>=.8f?2:1;
        return direction*Mathf.Min(amount,maximum);
    }
}

public sealed class DoorFrameInputGate
{
    readonly DoorFrameRepeatGate horizontal=new DoorFrameRepeatGate(),vertical=new DoorFrameRepeatGate(),depth=new DoorFrameRepeatGate();
    public void Reset(){horizontal.Reset();vertical.Reset();depth.Reset();}
    public Vector3 Step(bool tuning,PortalControllerInput.Hand left,PortalControllerInput.Hand right,bool pointerBusy,float now,int tool=0)
    {
        bool enabled=tuning&&!pointerBusy&&!left.trigger&&!right.trigger;
        float axis=tool==1?right.stick.x:right.stick.y;
        return new Vector3(horizontal.Step(enabled&&left.tracked&&tool==0&&DoorFrameAdjustment.Finite(left.stick.x),Direction(left.stick.x),now),
            vertical.Step(enabled&&left.tracked&&tool==0&&DoorFrameAdjustment.Finite(left.stick.y),Direction(left.stick.y),now),
            depth.Step(enabled&&right.tracked&&DoorFrameAdjustment.Finite(axis),Direction(axis),now,tool==2?1:tool==1?5:10));
    }
    static int Direction(float axis)=>axis<-.6f?-1:axis>.6f?1:0;
}

public sealed class DoorFrameButtonGate
{
    bool leftReady,rightReady;
    public void Reset(){leftReady=rightReady=false;}
    public char Step(bool enabled,PortalControllerInput.Hand left,PortalControllerInput.Hand right)
    {
        if(!enabled){Reset();return '\0';}
        char action='\0';
        if(!left.tracked)leftReady=false;
        else if(!left.primary&&!left.secondary)leftReady=true;
        else if(leftReady){leftReady=false;if(left.primary!=left.secondary)action=left.primary?'X':'Y';}
        if(!right.tracked)rightReady=false;
        else if(!right.primary&&!right.secondary)rightReady=true;
        else if(rightReady){rightReady=false;action=right.secondary?'B':'A';}
        return action;
    }
}
