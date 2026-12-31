using System;
using System.Collections.Generic;
namespace LivingNPC.Tests {
using LivingNPC;
internal static class Checks {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static V P(double x,double z){return new V(x+44,0,z-20);}
    static bool OpenPoint(V p,double clearance){return p.IsFinite;}
    static bool OpenSegment(V a,V b,double clearance){return a.IsFinite&&b.IsFinite;}
    static void Reject(Action operation,string reason){bool failed=false;try{operation();}catch(ArgumentException){failed=true;}Check(failed,reason);}
    static uint Mix(uint h,int n){return unchecked((h^(uint)n)*16777619u);}
    static int Bits(float f){return BitConverter.ToInt32(BitConverter.GetBytes(f),0);}
    static uint Trace(uint h,DistrictResidents pop){
        foreach(var e in pop.Entries){
            var b=e.Body;
            h=Mix(h,Bits(b.Pos.x)); h=Mix(h,Bits(b.Pos.z));
            h=Mix(h,(int)b.Act); h=Mix(h,b.Hidden?1:0);
            h=Mix(h,e.At);h=Mix(h,e.WorkBeats);
        }
        return h;
    }
    static DistrictResidents Make(bool crossing,int count=4) {
        
        var points=new List<V>();var edges=new List<int[]>();var plans=new List<DistrictResidentPlan>();
        if(!crossing){
            for(int i=0;i<count;i++){
                for(int k=0;k<4;k++)points.Add(P(-40+4*k,27+4*i));
                for(int k=0;k<3;k++)edges.Add(new[]{4*i+k,4*i+k+1});
                if(i>0)edges.Add(new[]{4*i-3,4*i+1});
                plans.Add(Plan(i,4*i,4*i+1,4*i+2,4*i+3));
            }
        } else {
            // First two paths cross at (-36,32), never share an actual destination.
            points.AddRange(new[]{P(-42,32),P(-30,32),P(-28,33),P(-28,35),
                                  P(-36,26),P(-36,38),P(-35,40),P(-34,42),
                                  P(-36,32)});
            edges.AddRange(new[]{new[]{0,8},new[]{8,1},new[]{1,2},new[]{2,3},new[]{4,8},new[]{8,5},new[]{5,6},new[]{6,7}});
            plans.Add(Plan(0,0,1,2,3));plans.Add(Plan(1,4,5,6,7));
            for(int i=2;i<4;i++){
                int start=points.Count;double z=24+(i-2)*18;
                for(int k=0;k<4;k++)points.Add(P(-24+4*k,z));
                for(int k=0;k<3;k++)edges.Add(new[]{start+k,start+k+1});
                plans.Add(Plan(i,start,start+1,start+2,start+3));
            }
        }
        var a=new int[edges.Count,2];
        for(int i=0;i<edges.Count;i++){a[i,0]=edges[i][0];a[i,1]=edges[i][1];}
        return new DistrictResidents(new DistrictGraph(points.ToArray(),a,OpenPoint,OpenSegment),plans.ToArray());
    }
    static DistrictResidentPlan Plan(int i,int h,int w,int r,int s){
        Job[] look={Job.Weaver,Job.Grocer,Job.Farmer,Job.Runner,Job.Cook,Job.Weaver};
        Activity[] work={Activity.Sort,Activity.Serve,Activity.Tidy,Activity.Inspect,Activity.Count,Activity.Trade};
        return new DistrictResidentPlan("district-"+i,look[i],work[i],h,w,r,s,1.35+.06*i,6+.12*i,21+.14*i,12+.19*i,17+.20*i);
    }
    static void Boundaries(){
        foreach(int size in new[]{1,6}){
            var p=Make(false,size);
            for(int t=1;t<=19200;t++)p.Step((9+t*DistrictResidents.Dt/20.0)%24,V.O,false,null);
            Check(p.Entries.Length==size,"wrong population");
            foreach(var e in p.Entries)Check(e.WorkVisits>=2&&e.BreakVisits>=2&&e.PublicVisits>=2&&e.Sleeps>=2&&e.Wakes>=2&&e.RouteFailures==0&&e.StallEvents==0,"boundary schedule");
        }
        Reject(()=>Make(false,0),"reject empty population");
        // Close the only connection after creation, then reopen. The host callback is authoritative.
        bool closed=false;
        var points=new[]{P(0,0),P(4,0),P(8,0),P(12,0)};
        Func<V,V,double,bool> segment=(a,b,r)=>!closed||Math.Min(a.x,b.x)>46||Math.Max(a.x,b.x)<46;
        var graph=new DistrictGraph(points,new int[,]{{0,1},{1,2},{2,3}},OpenPoint,segment);
        var pop=new DistrictResidents(graph,new[]{Plan(0,0,1,2,3)});
        closed=true;
        for(int i=0;i<300;i++)pop.Step(9,V.O,false,null);
        Check(pop.People[0].Pos.x<46,"crossed closed barrier");
        Check(pop.Entries[0].StallEvents>0,"did not detect blocked route");
        closed=false;
        for(int i=0;i<300;i++)pop.Step(9,V.O,false,null);
        Check(pop.Entries[0].WorkVisits>0&&pop.People[0].Act==Activity.Sort,"did not resume after reopening");
        Console.WriteLine("PASS: one/six residents and temporary barrier recovery");
    }
    static void Benchmark(int districts){
        if(districts<1||districts>250)throw new ArgumentOutOfRangeException("districts");
        var pops=new DistrictResidents[districts];
        for(int i=0;i<districts;i++)pops[i]=Make(true);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var times=new double[1920];
        for(int k=0;k<times.Length;k++){
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            double hour=(9+k*DistrictResidents.Dt/20.0)%24;
            foreach(var pop in pops)pop.Step(hour,V.O,false,null);
            times[k]=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
        timer.Stop();Array.Sort(times);
        Console.WriteLine("INDEPENDENT DISTRICTS benchmark: {0} districts, {1} residents, {2} ticks, {3:F2} ms total, tick p50 {4:F3}, p95 {5:F3}, p99 {6:F3} ms.",
            districts,districts*4,times.Length,timer.Elapsed.TotalMilliseconds,times[(int)(times.Length*.50)],times[(int)(times.Length*.95)],times[(int)(times.Length*.99)]);
        Console.WriteLine("No interactions between districts; synthetic open terrain, no graphics.");
    }
    static void Demo(){
        var pop=Make(true);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int tick=1;tick<=9600;tick++){
            double hour=(9+tick*DistrictResidents.Dt/20.0)%24;
            pop.Step(hour,V.O,false,null);
            if(tick%800==0){
                Console.WriteLine("Hour {0:F1}",hour);
                foreach(var e in pop.Entries) Console.WriteLine("  {0}: {1}, ({2:F2}, {3:F2})",e.Plan.Name,e.Body.Act,e.Body.Pos.x,e.Body.Pos.z);
            }
        }
        timer.Stop();Console.WriteLine("Demo: {0} ticks, 4 residents, {1:F2} ms including console output",9600,timer.Elapsed.TotalMilliseconds);
    }
    static uint Sim(bool crossing,bool inspect,bool blockers=false) {
        const int steps=19200; // Two complete 480 second town days at 20 Hz.
        var pop=Make(crossing);uint hash=2166136261u;double minGap=double.PositiveInfinity;
        V hero=P(-36,32),oldSpot=P(-22,24);var legacy=blockers?new[]{new Citizen(Job.Elder,"old-test",oldSpot,22,6,0,1.1)}:null;
        for(int tick=1;tick<=steps;tick++){
            var before=new V[pop.People.Length];
            for(int i=0;i<before.Length;i++)before[i]=pop.People[i].Pos;
            double hour=(9+tick*DistrictResidents.Dt/20.0)%24;
            pop.Step(hour,hero,blockers,legacy);hash=Trace(hash,pop);
            if(!inspect)continue;
            for(int i=0;i<before.Length;i++){
                var a=pop.People[i];
                Check((a.Pos-before[i]).Len<=a.Pace*DistrictResidents.Dt+.00002,"teleport "+i+" t"+tick);
                Check(OpenPoint(a.Pos,DistrictGraph.Clearance),"blocked body");
                Check(OpenSegment(before[i],a.Pos,DistrictGraph.Clearance),"blocked step");
                if(a.Hidden)continue;
                if(blockers){
                    Check((a.Pos-hero).Len>=.613,"hero overlap");
                    Check((a.Pos-oldSpot).Len>=.506,"legacy overlap");
                    Check((legacy[0].Pos-oldSpot).Len==0,"legacy actor modified");
                }
                for(int k=0;k<i;k++){
                    var b=pop.People[k];if(b.Hidden)continue;
                    double gap=(a.Pos-b.Pos).Len;minGap=Math.Min(minGap,gap);
                    Check(gap>=.506,"residents overlap "+i+"/"+k+" t"+tick+" gap "+gap);
                }
            }
        }
        foreach(var e in pop.Entries){
            Check(e.WorkVisits>=2&&e.BreakVisits>=2&&e.PublicVisits>=2&&e.Sleeps>=2&&e.Wakes>=2&&e.WorkBeats>0,
                e.Plan.Name+" unfinished schedule "+e.WorkVisits+"/"+e.BreakVisits+"/"+e.PublicVisits+"/"+e.Sleeps+"/"+e.Wakes);
            Check(e.RouteFailures==0&&e.StallEvents==0,"route or >5s stall "+e.Plan.Name+" stall="+e.MaxStall);
        }
        if(inspect)Console.WriteLine("SYNTHETIC "+(crossing?"cross":"lanes")+(blockers?" + blockers":"")+" "+steps+" ticks, 4 residents, min gap "+minGap.ToString("F3")+", trace "+hash.ToString("X8"));
        return hash;
    }
    static int Main(string[] args){
        // Dedicated headless process on synthetic data only.
        try{
            if(args.Length==1&&args[0]=="--demo"){Demo();return 0;}
            if(args.Length==2&&args[0]=="--benchmark"){Benchmark(int.Parse(args[1]));return 0;}
            Reject(()=>new DistrictGraph(new[]{P(double.NaN,0)},new int[0,2],OpenPoint,OpenSegment),"reject nonfinite node");
            Reject(()=>new DistrictGraph(new[]{P(0,0),P(4,0)},new int[,]{{0,3}},OpenPoint,OpenSegment),"reject invalid edge");
            Reject(()=>new DistrictResidentPlan("bad",Job.Cook,Activity.Serve,0,1,2,3,double.NaN,6,21,12,17),"reject invalid schedule");
            Reject(()=>Make(false).Step(double.NaN,V.O,false,null),"reject invalid time");
            bool rejected=false;
            try{new DistrictGraph(new[]{P(-40,31),P(-32,31)},new int[,]{{0,1}},OpenPoint,(a,b,r)=>V.DistanceSqToSegment(P(-36,31),a,b)>=(1+r)*(1+r));}
            catch(ArgumentException){rejected=true;}
            Check(rejected,"graph must reject wall crossing");
            Check(Sim(false,true)==Sim(false,false),"non deterministic lane trace");
            Check(Sim(true,true)==Sim(true,false),"non deterministic intersection trace");
            Check(Sim(true,true,true)==Sim(true,false,true),"non deterministic physical blockers trace");
            Boundaries();
            Console.WriteLine("PASS: public library, synthetic CPU fixtures only");
            return 0;
        }catch(Exception e){Console.WriteLine("FAIL "+e);return 1;}
    }
}
}
