using System;
using System.Reflection;
using UnityEngine;
public static class DoorPanelRound74ProductionCheck
{
    public static void Run()
    {
        if(typeof(DoorPanelRefiner).GetMethod("NormalizeAndSolve",BindingFlags.Static|BindingFlags.NonPublic)==null)throw new Exception("fused production method missing");
        DoorBoundaryRound30Check.Regression();
        DoorBoundaryRound30Check.VisualOnly();
        Debug.Log("[Round74Production] PASS");
    }
}
