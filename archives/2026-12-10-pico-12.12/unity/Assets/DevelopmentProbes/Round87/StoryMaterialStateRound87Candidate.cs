#if UNITY_EDITOR
using UnityEngine;

// Per-owner shader state only. Animation time still changes every running frame.
// No material enumeration/boxing, static cross-world cache or tracking/control logic.
public sealed class StoryMaterialStateRound87Candidate
{
    public const int NightFlag=1,SeasonFlag=2,TimeFlag=4;
    bool haveNight,haveSeason,haveTime,havePortal,haveVeil,full;
    int nightCount,seasonCount,timeCount,portalCount,veilCount;
    float night,season,time,veil;Vector4 plane;Color color;
    public bool Night(float value,int count)
    {if(haveNight&&nightCount==count&&night==value)return false;haveNight=true;nightCount=count;night=value;return true;}
    bool Season(float value,int count)
    {if(haveSeason&&seasonCount==count&&season==value)return false;haveSeason=true;seasonCount=count;season=value;return true;}
    bool Time(float value,int count)
    {if(haveTime&&timeCount==count&&time==value)return false;haveTime=true;timeCount=count;time=value;return true;}
    public int Mood(float nextNight,float nextSeason,float elapsed,int count)
    {int flags=Night(nextNight,count)?NightFlag:0;if(Season(nextSeason,count))flags|=SeasonFlag;if(Time(elapsed,count))flags|=TimeFlag;return flags;}
    public bool Portal(Vector4 value,bool nextFull,int count)
    {if(havePortal&&portalCount==count&&full==nextFull&&plane.x==value.x&&plane.y==value.y&&plane.z==value.z&&plane.w==value.w)return false;havePortal=true;portalCount=count;full=nextFull;plane=value;return true;}
    public bool Veil(float value,Color nextColor,int count)
    {if(haveVeil&&veilCount==count&&veil==value&&color.r==nextColor.r&&color.g==nextColor.g&&color.b==nextColor.b&&color.a==nextColor.a)return false;haveVeil=true;veilCount=count;veil=value;color=nextColor;return true;}
}

#endif
