using System;
using System.Collections.Generic;

namespace LivingNPC {
// Small independent pedestrian graph. World collision is supplied by the host.
public sealed class DistrictGraph {
    public const double Clearance = .253;
    readonly V[] points;
    readonly List<int>[] links;
    readonly Func<V,double,bool> passable;
    readonly Func<V,V,double,bool> segment;
    readonly Func<V,V,bool> shortcut;
    public DistrictGraph(V[] vertices, int[,] edges, Func<V,double,bool> pointClear, Func<V,V,double,bool> segmentClear, Func<V,V,bool> shortcutGuard=null) {
        if (vertices == null || vertices.Length == 0 || edges == null || edges.GetLength(1) != 2)
            throw new ArgumentException("District graph");
        if(pointClear==null||segmentClear==null)throw new ArgumentNullException("Collision callbacks");
        passable=pointClear;segment=segmentClear;points=(V[])vertices.Clone();shortcut=shortcutGuard;
        links = new List<int>[points.Length];
        for (int i=0; i<points.Length; i++) {
            V p=points[i];
            if (!p.IsFinite || Math.Abs(p.y)>.001 || !Passable(p))
                throw new ArgumentException("Blocked district node "+i);
            links[i]=new List<int>();
        }
        for (int e=0; e<edges.GetLength(0); e++) {
            int a=edges[e,0], b=edges[e,1];
            if (!Valid(a)||!Valid(b)||a==b||(points[a]-points[b]).Len<.05||
                !segment(points[a],points[b],Clearance))
                throw new ArgumentException("Blocked district link "+a+" - "+b);
            if (!links[a].Contains(b)) { links[a].Add(b); links[b].Add(a); }
        }
        foreach(var list in links) list.Sort();
    }
    public bool Valid(int i) { return i>=0&&i<points.Length; }
    public V Point(int i) { return points[i]; }
    public bool Passable(V p){return p.IsFinite&&passable(p,Clearance);}
    public bool CanShortcut(V a,V b){return a.IsFinite&&b.IsFinite&&segment(a,b,Clearance)&&(shortcut==null||shortcut(a,b));}
    // Called only on spawn/goal change. Small graph; no camera/observer or random inputs.
    public bool Path(int origin,int dest,List<int> path) {
        path.Clear();
        if (!Valid(origin)||!Valid(dest)) return false;
        int n=points.Length;
        var d=new double[n]; var prev=new int[n]; var done=new bool[n];
        for(int i=0;i<n;i++){d[i]=double.PositiveInfinity;prev[i]=-1;}
        d[origin]=0;
        for(int iteration=0;iteration<n;iteration++) {
            int a=-1; double best=double.PositiveInfinity;
            for(int i=0;i<n;i++) if(!done[i]&&d[i]<best){a=i;best=d[i];}
            if(a<0)return false; if(a==dest)break;
            done[a]=true;
            foreach(int b in links[a]){
                double next=d[a]+(points[a]-points[b]).Len;
                if(!done[b]&&next<d[b]){d[b]=next;prev[b]=a;}
            }
        }
        if(double.IsInfinity(d[dest]))return false;
        for(int v=dest;v!=origin;v=prev[v]) {
            if(v<0)throw new InvalidOperationException("District graph predecessor");
            path.Add(v);
        }
        path.Reverse(); return true;
    }
}

public sealed class DistrictResidentPlan {
    public readonly string Name;
    public readonly Job Look; // Occupation label and initial needs.
    public readonly Activity Work;
    public readonly int Home,Workplace,Break,Public;
    public readonly double Pace,Wake,Bed,Lunch,EndWork;
    public DistrictResidentPlan(string name, Job look,Activity work,int home,int workplace,int rest,int square,
                                double pace,double wake,double bed,double lunch,double endWork) {
        if (look!=Job.Weaver&&look!=Job.Grocer&&look!=Job.Farmer&&look!=Job.Cook&&look!=Job.Runner)
            throw new ArgumentException("District visual job");
        if(work!=Activity.Sort&&work!=Activity.Inspect&&work!=Activity.Tidy&&work!=Activity.Serve&&work!=Activity.Trade&&work!=Activity.Count)
            throw new ArgumentException("District visual activity");
        if(string.IsNullOrWhiteSpace(name)||!V.Finite(pace)||!V.Finite(wake)||!V.Finite(bed)||!V.Finite(lunch)||!V.Finite(endWork)||pace<.8||pace>2.2||wake<5||wake>8||bed<19||bed>23||lunch<11||lunch>14||endWork<16||endWork>18)
            throw new ArgumentException("District schedule");
        Name=name; Look=look; Work=work; Home=home; Workplace=workplace; Break=rest; Public=square;
        Pace=pace; Wake=wake; Bed=bed; Lunch=lunch; EndWork=endWork;
    }
}

public sealed class DistrictResidents {
    enum Phase { Home,Work,Break,Public }
    public sealed class Entry {
        // Each resident owns a separate simulation state.
        public readonly Citizen Body;
        public readonly DistrictResidentPlan Plan;
        public int At,Target=-1,Next;
        public readonly List<int> Path=new List<int>();
        public int WorkVisits,BreakVisits,PublicVisits,Sleeps,Wakes,WorkBeats;
        public double Worked,Stall,MaxStall;
        public int RouteFailures,StallEvents;
        internal double lastBeat;
        internal int failureGoal=-1;
        internal bool needBreak,blocked,bypassing;
        internal int bypassFor=-1,progressFor=-1;
        internal V via;
        internal readonly List<V> detour=new List<V>();
        internal int detourNext;
        internal double retry;
        internal double bestDistance=double.PositiveInfinity,progressWait;
        internal Entry(DistrictResidentPlan plan,V at) {
            Plan=plan; At=plan.Home;
            Body=new Citizen(plan.Look,plan.Name,at,plan.Bed,plan.Wake,0,plan.Pace);
            Body.Wants="Start the day";
        }
    }
    public readonly Entry[] Entries;
    public readonly Citizen[] People; // Host may read the state for rendering.
    readonly DistrictGraph graph;
    readonly Dictionary<int,Entry> claims=new Dictionary<int,Entry>();
    readonly List<int> release=new List<int>();
    public const double Dt=.05;
    const double separation=.52,heroSeparation=.62;
    static readonly double[] detours={.56,-.56,1.05,-1.05,1.57,-1.57,2.1,-2.1};
    public DistrictResidents(DistrictGraph street,DistrictResidentPlan[] plans) {
        if(street==null||plans==null||plans.Length<1||plans.Length>6)throw new ArgumentException("Small district population (1-6)");
        graph=street;
        Entries=new Entry[plans.Length];People=new Citizen[plans.Length];
        var sites=new HashSet<int>();var names=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<plans.Length;i++) {
            var p=plans[i];
            if(p==null||!names.Add(p.Name)||!graph.Valid(p.Home)||!graph.Valid(p.Workplace)||!graph.Valid(p.Break)||!graph.Valid(p.Public)||
                !sites.Add(p.Home)||!sites.Add(p.Workplace)||!sites.Add(p.Break)||!sites.Add(p.Public))
                throw new ArgumentException("District duplicate or invalid site "+i);
            var path=new List<int>();
            if(!graph.Path(p.Home,p.Workplace,path)||!graph.Path(p.Workplace,p.Break,path)||!graph.Path(p.Break,p.Public,path)||!graph.Path(p.Public,p.Home,path))
                throw new ArgumentException("Unreachable district site "+i);
            Entries[i]=new Entry(p,graph.Point(p.Home));People[i]=Entries[i].Body;
            Entries[i].Body.Hunger=Clamp(Entries[i].Body.Hunger+i*.035);
        }
    }
    static double Clamp(double x){return Math.Max(0,Math.Min(1,x));}
    static bool Bed(DistrictResidentPlan p,double hour){return hour>=p.Bed||hour<p.Wake;}
    static double Yaw(V d){return Math.Atan2(d.x,-d.z);}
    static Phase Choose(Entry e,double hour) {
        var p=e.Plan; var b=e.Body;
        if(Bed(p,hour)||hour>=p.Bed-.45)return Phase.Home;
        if(hour>=p.EndWork)return Phase.Public;
        if(b.Hunger>.76||b.Fatigue>.76)e.needBreak=true;
        if(b.Hunger<.33&&b.Fatigue<.33)e.needBreak=false;
        if(e.needBreak||(hour>=p.Lunch&&hour<p.Lunch+.65))return Phase.Break;
        return Phase.Work;
    }
    static int Site(Entry e,Phase phase) {
        switch(phase){case Phase.Home:return e.Plan.Home; case Phase.Work:return e.Plan.Workplace;
            case Phase.Break:return e.Plan.Break;default:return e.Plan.Public;}
    }
    static void ActivityAt(Entry e,Activity a,string intent,double dt) {
        var b=e.Body;
        if(b.Act!=a){b.Act=b.Task=a;b.Elapsed=0;}
        b.Wants=intent;b.Elapsed+=dt;
    }
    static void Stay(Entry e,Phase phase,double hour,double dt) {
        var b=e.Body;
        switch(phase) {
            case Phase.Home:
                if(Bed(e.Plan,hour)) {
                    if(!b.Hidden){e.Sleeps++;b.Hidden=true;b.Act=b.Task=Activity.Sleep;b.Elapsed=0;b.Wants="Sleeping at home";}
                } else ActivityAt(e,Activity.Wait,"Resting near home",dt);
                break;
            case Phase.Work:
                if(b.Act!=e.Plan.Work)e.WorkVisits++;
                ActivityAt(e,e.Plan.Work,"Working in the district",dt);
                e.Worked+=dt;
                // Evidence of work time/animation only; no fabricated goods ledger.
                while(e.Worked>=e.lastBeat+3.0){e.WorkBeats++;e.lastBeat+=3.0;}
                break;
            case Phase.Break:
                if(b.Act!=Activity.Rest&&b.Act!=Activity.Snack)e.BreakVisits++;
                ActivityAt(e,b.Hunger>.33?Activity.Snack:Activity.Rest,"Taking a break",dt); break;
            default:
                if(b.Act!=Activity.Lookout)e.PublicVisits++;
                ActivityAt(e,Activity.Lookout,"Spending the evening outside",dt); break;
        }
    }
    bool Route(Entry e,int goal) {
        e.Next=0;e.Target=goal;e.bypassing=false;e.detour.Clear();e.detourNext=0;
        if(graph.Path(e.At,goal,e.Path)){e.failureGoal=-1;return true;}
        if(e.failureGoal!=goal){e.RouteFailures++;e.failureGoal=goal;}
        return false;
    }
    static bool ClearPerson(V old,V next,V other,double gap) {
        double before=(old-other).Len2,after=(next-other).Len2;
        return after>=gap*gap||after>before+.000001;
    }
    bool CanMove(Entry e,V next,V goal,bool detour,V hero,bool hasHero,Citizen[] oldPeople) {
        V old=e.Body.Pos;
        if(!graph.CanShortcut(old,next)||
           detour&&!graph.CanShortcut(next,goal))return false;
        foreach(var other in People)
            if(other!=e.Body&&!other.Hidden&&!ClearPerson(old,next,other.Pos,separation))return false;
        if(oldPeople!=null) foreach(var other in oldPeople)
            if(!other.Hidden&&!other.Riding&&!ClearPerson(old,next,other.Pos,separation))return false;
        return !hasHero||ClearPerson(old,next,hero,heroSeparation);
    }
    bool Move(Entry e,V goal,double dt,V hero,bool hasHero,Citizen[] oldPeople) {
        var b=e.Body; var delta=goal-b.Pos;
        if(delta.Len<.00001)return true;
        V step=delta.Unit*Math.Min(delta.Len,b.Pace*dt);
        V chosen=b.Pos+step;
        if(!CanMove(e,chosen,goal,false,hero,hasHero,oldPeople)){
            bool found=false; V forward=delta.Unit,right=new V(-forward.z,0,forward.x);
            foreach(double angle in detours) {
                V option=b.Pos+(forward*Math.Cos(angle)+right*Math.Sin(angle))*Math.Min(b.Pace*dt,delta.Len);
                if(CanMove(e,option,goal,true,hero,hasHero,oldPeople)){chosen=option;found=true;break;}
            }
            if(!found)return false;
        }
        V moved=chosen-b.Pos;
        b.Pos=chosen;
        if(moved.Len>.00001){b.Yaw+=Math.Atan2(Math.Sin(Yaw(moved)-b.Yaw),Math.Cos(Yaw(moved)-b.Yaw))*.46;b.Stride+=moved.Len*4.68;}
        return (b.Pos-goal).Len<.00001;
    }
    static bool ClearLine(V from,V to,V person,double gap) {
        double closest=V.DistanceSqToSegment(person,from,to);
        return closest>=gap*gap-.000001;
    }
    bool SegmentPeople(Entry e,V from,V to,V hero,bool hasHero,Citizen[] legacy) {
        if(hasHero&&!ClearLine(from,to,hero,heroSeparation))return false;
        foreach(var b in People)if(b!=e.Body&&!b.Hidden&&!ClearLine(from,to,b.Pos,separation))return false;
        if(legacy!=null)foreach(var b in legacy)if(!b.Hidden&&!b.Riding&&!ClearLine(from,to,b.Pos,separation))return false;
        return true;
    }
    void DetourAround(Entry e,V goal,V blocker,double gap,V hero,bool hasHero,Citizen[] legacy,ref V best,ref double cost) {
        if(ClearLine(e.Body.Pos,goal,blocker,gap))return;
        // A persistent waypoint, not frame-by-frame steering around a circle.
        for(int ring=0;ring<3;ring++)for(int k=0;k<16;k++){
            double a=k*Math.PI/8, r=gap+.12+.23*ring;
            V p=blocker+new V(Math.Cos(a)*r,0,Math.Sin(a)*r);
            double distance=(e.Body.Pos-p).Len+(p-goal).Len;
            if(distance>=cost||!graph.CanShortcut(e.Body.Pos,p)||!graph.CanShortcut(p,goal))continue;
            if(!SegmentPeople(e,e.Body.Pos,p,hero,hasHero,legacy)||!SegmentPeople(e,p,goal,hero,hasHero,legacy))continue;
            cost=distance;best=p;
        }
    }
    bool TryDetour(Entry e,V goal,V hero,bool hasHero,Citizen[] legacy,out V best){
        best=V.O;double cost=double.PositiveInfinity;
        if(hasHero)DetourAround(e,goal,hero,heroSeparation,hero,hasHero,legacy,ref best,ref cost);
        foreach(var b in People)if(b!=e.Body&&!b.Hidden)
            DetourAround(e,goal,b.Pos,separation,hero,hasHero,legacy,ref best,ref cost);
        if(legacy!=null)foreach(var b in legacy)if(!b.Hidden&&!b.Riding)
            DetourAround(e,goal,b.Pos,separation,hero,hasHero,legacy,ref best,ref cost);
        return !double.IsInfinity(cost);
    }
    bool LocalDetour(Entry e,V goal,V hero,bool hasHero,Citizen[] legacy,List<V> output){
        output.Clear();
        V start=e.Body.Pos;
        if(graph.CanShortcut(start,goal)&&SegmentPeople(e,start,goal,hero,hasHero,legacy)){output.Add(goal);return true;}
        // Small bounded local route only when a physical body covers an intermediate
        // waypoint; never add a new road or alter collision geometry.
        const double cell=.28,pad=1.30;
        double left=Math.Min(start.x,goal.x)-pad,top=Math.Min(start.z,goal.z)-pad;
        double width=1+Math.Ceiling((Math.Abs((double)start.x-goal.x)+2*pad)/cell);
        double height=1+Math.Ceiling((Math.Abs((double)start.z-goal.z)+2*pad)/cell);
        if(width*height>900)return false;
        int w=(int)width,h=(int)height;
        int n=w*h;var p=new V[n];var good=new bool[n];var done=new bool[n];var d=new double[n];var prev=new int[n];
        for(int z=0;z<h;z++)for(int x=0;x<w;x++){
            int i=z*w+x;p[i]=new V(left+x*cell,0,top+z*cell);
            good[i]=graph.Passable(p[i])&&
                !NodeBlocked(e,p[i],hero,hasHero,legacy);
            d[i]=double.PositiveInfinity;prev[i]=-1;
            double near=(p[i]-start).Len;
            if(good[i]&&near<.60&&graph.CanShortcut(start,p[i])&&SegmentPeople(e,start,p[i],hero,hasHero,legacy))d[i]=near;
        }
        int last=-1;
        for(int step=0;step<n;step++){
            int a=-1;double best=double.PositiveInfinity;
            for(int i=0;i<n;i++)if(good[i]&&!done[i]&&!double.IsInfinity(d[i])){
                double f=d[i]+(p[i]-goal).Len;
                if(f<best){best=f;a=i;}
            }
            if(a<0)break;
            if((p[a]-goal).Len<.60&&graph.CanShortcut(p[a],goal)&&SegmentPeople(e,p[a],goal,hero,hasHero,legacy)){
                last=a;break;
            }
            done[a]=true;int ax=a%w,az=a/w;
            for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){
                if(dx==0&&dz==0||ax+dx<0||ax+dx>=w||az+dz<0||az+dz>=h)continue;
                int b=(az+dz)*w+ax+dx;
                if(!good[b]||done[b])continue;
                double next=d[a]+(p[b]-p[a]).Len;
                if(next>=d[b]||!graph.CanShortcut(p[a],p[b])||!SegmentPeople(e,p[a],p[b],hero,hasHero,legacy))continue;
                d[b]=next;prev[b]=a;
            }
        }
        if(last<0)return false;
        var back=new List<V>();
        for(int i=last;i>=0;i=prev[i])back.Add(p[i]);back.Reverse();back.Add(goal);
        // Keep only necessary turns; every shortened segment retains both checks.
        int k=0;V at=start;
        while(k<back.Count){int next=back.Count-1;
            while(next>k&&(!graph.CanShortcut(at,back[next])||!SegmentPeople(e,at,back[next],hero,hasHero,legacy)))next--;
            output.Add(back[next]);at=back[next];k=next+1;
        }
        return true;
    }
    bool NodeBlocked(Entry e,V point,V hero,bool hasHero,Citizen[] legacy){
        if(hasHero&&(point-hero).Len2<heroSeparation*heroSeparation)return true;
        foreach(var b in People)if(b!=e.Body&&!b.Hidden&&(b.Pos-point).Len2<separation*separation)return true;
        if(legacy!=null)foreach(var b in legacy)if(!b.Hidden&&!b.Riding&&(b.Pos-point).Len2<separation*separation)return true;
        return false;
    }
    bool CrossingFree(Entry e,int node,V point){
        // Reserve a junction while crossing it. The next visitor stops outside the
        // .9 m approach, rather than both walkers pursuing exactly the same point.
        if((e.Body.Pos-point).Len>.95)return true;
        Entry holder;
        if(claims.TryGetValue(node,out holder))return holder==e;
        claims[node]=e;return true;
    }
    void ReleaseCrossings(){
        release.Clear();
        foreach(var pair in claims){
            Entry e=pair.Value;
            bool approaching=e.Next<e.Path.Count&&e.Path[e.Next]==pair.Key;
            if(e.Body.Hidden||!approaching&&((e.Body.Pos-graph.Point(pair.Key)).Len>.64||
                e.Next>=e.Path.Count&&e.Body.Act!=Activity.Walk))
                release.Add(pair.Key);
        }
        foreach(int node in release)claims.Remove(node);
    }
    // Call once per fixed 20 Hz simulation tick. The optional obstruction is physical,
    // never a rendering camera. Legacy people are read-only external blockers.
    public void Step(double hour,V hero,bool hasHero,Citizen[] legacyPeople) {
        if(!V.Finite(hour)||hour<0||hour>=24||hasHero&&!hero.IsFinite)throw new ArgumentOutOfRangeException("Simulation input");
        if(legacyPeople!=null)foreach(var other in legacyPeople)if(other==null||!other.Pos.IsFinite)throw new ArgumentException("External blocker");
        double dt=Dt;
        ReleaseCrossings();
        foreach(Entry e in Entries) {
            Citizen b=e.Body;
            b.Previous=b.Pos;b.OldYaw=b.Yaw;b.OldStride=b.Stride;
            b.Fatigue=Clamp(b.Fatigue+dt*(b.Hidden?-.014:b.Act==Activity.Rest||b.Act==Activity.Snack?-.13:.0039));
            b.Hunger=Clamp(b.Hunger+dt*(b.Hidden?.0012:b.Act==Activity.Snack?-.20:.0049));
            if(b.Hidden) {
                if(Bed(e.Plan,hour))continue;
                b.Hidden=false;e.Wakes++;ActivityAt(e,Activity.Wait,"Leaving home",dt);
            }
            Phase phase=Choose(e,hour); int goal=Site(e,phase);
            // Do not jump between graph nodes. A changed schedule uses the next reached junction.
            if(e.Next>=e.Path.Count) {
                if(e.At==goal) {
                    if((b.Pos-graph.Point(goal)).Len<.00001) {Stay(e,phase,hour,dt);continue;}
                    // Only normally reachable after a small avoidance displacement.
                    e.Path.Clear();e.Path.Add(goal);e.Target=goal;e.Next=0;
                } else if(!Route(e,goal)){ActivityAt(e,Activity.Wait,"Route unavailable",dt);continue;}
            }
            int next=e.Path[e.Next];V at=graph.Point(next);
            e.retry=Math.Max(0,e.retry-dt);
            if(e.bypassFor!=next){e.bypassing=false;e.detour.Clear();e.detourNext=0;}
            // A physical obstacle may cover the center of a middle waypoint.
            // Validate a real route to the following one; only then skip this index.
            if(e.detourNext>=e.detour.Count&&e.Next+1<e.Path.Count&&NodeBlocked(e,at,hero,hasHero,legacyPeople)&&e.retry==0){
                int later=e.Path[e.Next+1];V p=graph.Point(later);
                if(!NodeBlocked(e,p,hero,hasHero,legacyPeople)&&LocalDetour(e,p,hero,hasHero,legacyPeople,e.detour)){
                    e.Next++;next=later;at=p;e.bypassing=false;e.detourNext=0;e.bypassFor=next;
                }else{e.detour.Clear();e.detourNext=0;e.retry=.50;}
            }
            V start=b.Pos;b.Target=at;
            bool reserved=CrossingFree(e,next,at);
            if(reserved&&!e.bypassing&&e.detourNext>=e.detour.Count&&!SegmentPeople(e,b.Pos,at,hero,hasHero,legacyPeople)&&e.retry==0){
                V via;
                if(TryDetour(e,at,hero,hasHero,legacyPeople,out via)){
                    e.via=via;e.bypassing=true;e.bypassFor=next;
                }else if(LocalDetour(e,at,hero,hasHero,legacyPeople,e.detour)){
                    e.detourNext=0;e.bypassFor=next;
                }else{e.detour.Clear();e.detourNext=0;e.retry=.50;}
            }
            bool local=e.detourNext<e.detour.Count;
            V moveTarget=local?e.detour[e.detourNext]:e.bypassing?e.via:at;
            // Do not circle inside an actually impassable occupied doorway/corner.
            // A stationary blocker can make a legal street temporarily unavailable.
            bool waiting=!reserved||!local&&!e.bypassing&&!SegmentPeople(e,b.Pos,at,hero,hasHero,legacyPeople);
            if(waiting){
                ActivityAt(e,Activity.Wait,"Waiting for clear passage",dt);
                Entry holder;if(claims.TryGetValue(next,out holder)&&holder==e)claims.Remove(next);
            }else ActivityAt(e,Activity.Walk,"Walking",dt);
            bool reached=!waiting&&Move(e,moveTarget,dt,hero,hasHero,legacyPeople);
            if(reached&&local){e.detourNext++;reached=e.detourNext>=e.detour.Count;if(reached){e.detour.Clear();e.detourNext=0;}}
            else if(reached&&e.bypassing){e.bypassing=false;reached=false;}
            if(e.progressFor!=next){e.progressFor=next;e.bestDistance=double.PositiveInfinity;e.progressWait=0;}
            double left=(b.Pos-at).Len;
            if(left<e.bestDistance-.12){e.bestDistance=left;e.progressWait=0;}
            else if(!reached)e.progressWait+=dt;
            // Small oscillations are not progress; an actual reached junction resets the clock.
            if(e.progressWait>5&&!e.blocked){e.StallEvents++;e.blocked=true;}
            if(reached) {
                // Move has reached this exact node within floating tolerance, with no snap.
                e.At=next;e.Next++;e.Stall=0;e.blocked=false;e.progressFor=-1;e.bypassing=false;e.detour.Clear();e.detourNext=0;
                if(e.Next<e.Path.Count&&goal!=e.Target) {e.Path.Clear();e.Next=0;}
            } else if((b.Pos-start).Len<.001) {
                e.Stall+=dt;e.MaxStall=Math.Max(e.MaxStall,e.Stall);
                if(e.Stall>5&&!e.blocked){e.StallEvents++;e.blocked=true;}
            } else {e.Stall=0;}
        }
    }
}
}
