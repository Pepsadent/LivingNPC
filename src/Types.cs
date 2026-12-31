using System;
namespace LivingNPC {
public struct V {
    public float x,y,z;
    public V(double x,double y,double z){this.x=(float)x;this.y=(float)y;this.z=(float)z;}
    public static V operator +(V a,V b){return new V(a.x+b.x,a.y+b.y,a.z+b.z);}
    public static V operator -(V a,V b){return new V(a.x-b.x,a.y-b.y,a.z-b.z);}
    public static V operator *(V a,double k){return new V(a.x*k,a.y*k,a.z*k);}
    public static V operator /(V a,double k){return a*(1/k);}
    public float Len2{get{return x*x+y*y+z*z;}}
    public float Len{get{return (float)Math.Sqrt(Len2);}}
    public V Unit{get{float l=Len;return l<.0000001f?new V(0,1,0):this/l;}}
    public static readonly V O=new V();
    public static bool Finite(double d){return !double.IsNaN(d)&&!double.IsInfinity(d);}
    public bool IsFinite{get{return Finite(x)&&Finite(y)&&Finite(z);}}
    public static double DistanceSqToSegment(V p,V a,V b) {
        double dx=(double)b.x-a.x,dz=(double)b.z-a.z,l=dx*dx+dz*dz;
        double t=l<=1e-12?0:Math.Max(0,Math.Min(1,((p.x-a.x)*dx+(p.z-a.z)*dz)/l));
        double ex=p.x-(a.x+t*dx),ez=p.z-(a.z+t*dz);
        return ex*ex+ez*ez;
    }
}
// Values retained from the extracted simulation so initial needs remain unchanged.
public enum Job { Grocer=7,Cook=13,Weaver=14,Runner=15,Elder=16,Farmer=17 }
public enum Activity { Wait=0,Walk=1,Snack=3,Rest=4,Sleep=7,Lookout=11,Sort=20,Count=25,Inspect=26,Serve=29,Tidy=30,Trade=34 }
public sealed class Citizen {
    public readonly Job Job;
    public readonly string Name;
    public readonly double SleepAt,WakeAt,Pace;
    public V Pos,Target,Previous;
    public double OldYaw,OldStride,Yaw,Stride,Elapsed,Hunger,Fatigue;
    public bool Hidden,Riding;
    public Activity Act,Task;
    public string Wants;
    public Citizen(Job job,string name,V start,double sleep,double wake,double yaw,double speed) {
        Job=job;Name=name;Previous=Pos=Target=start;SleepAt=sleep;WakeAt=wake;Pace=speed;
        OldYaw=Yaw=yaw;Hunger=.16+.033*((int)job*7%11);Fatigue=.08+.029*((int)job*5%7);
        Act=Task=Activity.Wait;Wants="Waiting";
    }
}
}
