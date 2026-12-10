using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Unity.Jobs.LowLevel.Unsafe;

// Restricts this background test process only; it does not change the system power plan.
public static class LeafLimitedCpuCheck
{
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetProcessAffinityMask(IntPtr process,UIntPtr mask);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessAffinityMask(IntPtr process,out UIntPtr mask,out UIntPtr system);
    public static void Run()
    {
        string dir=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");
        if(!GetProcessAffinityMask(new IntPtr(-1),out var original,out _))throw new Exception("affinity unavailable");
        ulong available=original.ToUInt64(),chosen=0;int n=0;
        for(int i=0;i<64&&n<2;i++)if((available&(1UL<<i))!=0){chosen|=1UL<<i;n++;}
        if(n!=2)throw new Exception("two logical CPUs unavailable");
        var priority=Process.GetCurrentProcess().PriorityClass;
        try
        {
            Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;
            if(!SetProcessAffinityMask(new IntPtr(-1),new UIntPtr(chosen)))throw new Exception("affinity limit failed");
            if(!GetProcessAffinityMask(new IntPtr(-1),out var actual,out _)||actual.ToUInt64()!=chosen)throw new Exception("affinity not applied");
            if(JobsUtility.JobWorkerCount!=2)throw new Exception("launch with -job-worker-count 2");
            File.WriteAllText(Path.Combine(dir,"低算力条件.txt"),"logical_cpu_count=2\naffinity_mask="+chosen+"\njob_workers="+JobsUtility.JobWorkerCount+"\nPC CPU test, not PICO hardware emulation or VR FPS measurement\n");
            LeafCandidateInferenceCheck.RunWithScheduleProfile();
        }
        finally{SetProcessAffinityMask(new IntPtr(-1),original);Process.GetCurrentProcess().PriorityClass=priority;}
    }
}
