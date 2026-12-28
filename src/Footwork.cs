using System;

// Keep load-bearing paws in world coordinates. Free the pair that needs to
// move most and use a shorter, lower step when the cat is merely settling.
internal sealed class Footwork
{
    struct Foot
    {
        public V home,from,to;
        public double clock,duration,height;
        public bool planted,stepping;
    }
    readonly Foot[] legs=new Foot[4];
    readonly double[] strain=new double[4];
    readonly V[] preferred=new V[4];

    public void Reset() { Array.Clear(legs,0,legs.Length); }

    public void Rescale(double factor)
    {
        if (factor <= 0 || Math.Abs(factor - 1.0) < 1e-6) return;
        for (int i = 0; i < legs.Length; i++)
        {
            legs[i].home *= factor;
            legs[i].from *= factor;
            legs[i].to *= factor;
        }
    }

    public double AlignStride(bool fast,Posture old)
    {
        double best=double.PositiveInfinity,phase=0;
        // Match support contacts, not the previous wall-clock time. A walk can
        // turn into a run with either of the front paws leading.
        for(int sample=0;sample<24;sample++)
        {
            double t=sample/24.0,score=0;
            for(int j=0;j<4;j++)
            {
                double curl;
                V d=Moves.Step(fast,t,j,fast?100:40,out curl)-old.Foot(j);
                score+=d.z*d.z+2*d.y*d.y;
            }
            if(score<best){phase=t;best=score;}
        }
        return phase;
    }

    public void Plant(ref Posture p,Pursuit path,double dt,int swat,bool stationary,bool lifted,double carry)
    {
        V forward=Pursuit.Forward(path.yaw+p.yaw),side=Pursuit.Right(path.yaw+p.yaw);
        V origin=path.center+p.offset;
        int active=0;
        double pace=path.travel.Length+20*Math.Abs(path.turnRate);
        double duration=Ease.Bound(.17-pace*.0002,.09,.17);
        bool quiet=path.speed<14&&Math.Abs(path.turnRate)<.6;
        for(int i=0;i<4;i++)
        {
            V foot=p.Foot(i);
            preferred[i]=origin+side*foot.x+forward*foot.z;
            bool reaching=i<2 && (carry>.02||swat==3||swat==i+1);
            Foot leg=legs[i];
            if(lifted||foot.y>.9||reaching)
            {
                leg.planted=leg.stepping=false;
                leg.home=preferred[i];leg.height=0;strain[i]=-1;
            }
            else if(leg.stepping)
            {
                leg.clock+=dt;
                double u=Ease.Limit(leg.clock/leg.duration);
                leg.to=V.Mix(leg.to,preferred[i]+path.travel*(duration*.53),Ease.Ramp(u,.73,.33));
                leg.home=V.Mix(leg.from,leg.to,Ease.Smooth(u));
                foot.y+=leg.height*Math.Sin(u*Math.PI);
                p.Put(i,foot);
                leg.stepping=u<1;leg.planted=!leg.stepping;
                if(leg.stepping)active++;
                strain[i]=-1;
            }
            else
            {
                if(!leg.planted){leg.home=preferred[i];leg.planted=true;}
                strain[i]=(leg.home-preferred[i]).Length;
            }
            legs[i]=leg;
        }
        for(int n=0;n<4;n++)
        {
            int index=-1;
            double worst=0;
            for(int j=0;j<4;j++)if(strain[j]>worst){index=j;worst=strain[j];}
            if(index<0)break;
            strain[index]=-1;
            bool large=worst>17;
            if(large || (active<2 && !legs[index^1].stepping && worst>(quiet&&stationary?2.2:9)))
            {
                Foot f=legs[index];
                f.stepping=true;f.clock=0;f.duration=duration*(large?.75:1);
                f.from=f.home;f.to=preferred[index];f.height=Ease.Bound(3+worst*.35,4,9);
                legs[index]=f;active++;
            }
        }
        for(int i=0;i<4;i++)
        {
            V delta=legs[i].home-preferred[i];
            double size=delta.Length;
            if(size>16)delta=delta*(16/size);
            V foot=p.Foot(i);
            foot.x+=delta.Dot(side);
            foot.z+=delta.Dot(forward);
            p.Put(i,foot);
        }
    }
}

// Detects BOTH rapid back-and-forth shaking AND circular mouse swirling (spin-to-dizzy!).
// DPI-aware so gentle shakes/swirls trigger purr360 and vigorous shakes/swirls trigger spinFall.
internal sealed class ShakeDetector
{
    V start,last,axis;
    double since,changed,total,previousLength,blocked;
    int hard;
    // Circular swirl tracker (accumulates signed heading turn of cursor velocity!)
    V swirlPrev,swirlVel;
    double swirlAngle,swirlDist,swirlStart,swirlLast,swirlAvgX,swirlAvgZ;
    int swirlSamples;

    public int Count {get;private set;}
    public V Middle {get;private set;}
    public double Width {get;private set;}
    // Which way the pointer has been circling: 1 clockwise on screen, -1 the other way, 0 when it only went to and fro.
    public int Turn {get{return Math.Abs(swirlAngle)<Math.PI?lastTurn:Math.Sign(swirlAngle);}}
    int lastTurn;

    public void Clear(V v,double t,double lockout=0)
    {
        start=last=Middle=v;axis=new V();Count=hard=0;previousLength=total=0;
        since=changed=t;blocked=t+lockout;
        ResetSwirl(v,t);
    }

    void ResetSwirl(V v,double t)
    {
        swirlPrev=v;swirlVel=new V();
        lastTurn=0;swirlAngle=0;swirlDist=0;swirlStart=swirlLast=t;
        swirlAvgX=v.x;swirlAvgZ=v.z;swirlSamples=0;
    }

    public int Push(V v,double t,double dpi=1.0)
    {
        double sc=Math.Max(0.75,dpi);
        if(t<blocked){start=last=swirlPrev=v;since=changed=swirlStart=swirlLast=t;return 0;}

        // 1) Circular swirl detector: swirling the mouse rapidly in circles -> dizzy spinFall!
        if(t-swirlLast>.28)ResetSwirl(v,t);
        V sd=v-swirlPrev;
        double sLenSq=sd.x*sd.x+sd.z*sd.z;
        if(sLenSq>=22.0*sc*sc)
        {
            double sLen=Math.Sqrt(sLenSq);
            double sDt=Math.Max(.004,t-swirlLast);
            if(swirlVel.x*swirlVel.x+swirlVel.z*swirlVel.z>1.0)
            {
                double cross=swirlVel.x*sd.z-swirlVel.z*sd.x;
                double dot=swirlVel.x*sd.x+swirlVel.z*sd.z;
                double dAng=Math.Atan2(cross,dot);
                // Keep accumulating if turning in the same rotational sense (allow tiny jitter)
                if(Math.Abs(dAng)<2.35)
                {
                    if(swirlAngle!=0 && Math.Sign(dAng)!=0 && Math.Sign(dAng)!=Math.Sign(swirlAngle) && Math.Abs(dAng)>.65)
                        ResetSwirl(v,t);
                    else
                    {
                        swirlAngle+=dAng;
                        swirlDist+=sLen;
                        swirlAvgX+=v.x;swirlAvgZ+=v.z;swirlSamples++;
                    }
                }
            }
            else
            {
                swirlStart=t-sDt;
                swirlAvgX=v.x;swirlAvgZ=v.z;swirlSamples=1;
            }
            swirlVel=sd;
            swirlPrev=v;
            swirlLast=t;

            double elapsed=Math.Max(.05,t-swirlStart);
            if(elapsed>1.85)
            {
                // Decay window gently so continuous swirling always triggers instead of hard resetting
                swirlAngle*=.55;swirlDist*=.55;swirlStart=t-.75;
            }
            double absTurns=Math.Abs(swirlAngle)/Ease.Tau;
            double avgSpeed=swirlDist/elapsed;
            // Fast circular swirl (>= 1.75 turns, brisk speed) -> dizzy spinFall!
            if(absTurns>=1.75 && avgSpeed>420*sc && swirlDist>240*sc)
            {
                Middle=new V(swirlAvgX/Math.Max(1,swirlSamples),0,swirlAvgZ/Math.Max(1,swirlSamples));
                Width=Math.Min(180*sc,swirlDist/(Math.Max(1,absTurns)*Math.PI));
                int turn=Math.Sign(swirlAngle);
                ResetSwirl(v,t);
                lastTurn=turn;
                return 2;
            }
        }

        // 2) Back-and-forth linear shake detector (DPI-tolerant!)
        if(t-changed>.38){start=last=v;axis=new V();Count=hard=0;previousLength=total=0;since=changed=t;return 0;}
        V delta=v-last;
        if(delta.Squared<10*sc*sc)return 0;
        changed=t;
        V stroke=last-start;
        if(axis.Squared<.5)axis=delta.Unit(V.X);
        double len=stroke.Length;
        if(delta.Dot(axis)<-1.5 && len>=7*sc)
        {
            double duration=Math.Max(.01,t-since);
            double speed=len/duration;
            bool aligned=delta.Unit(axis).Dot(stroke.Unit(axis))<-.62;
            if(!aligned||duration>.40||speed<36*sc||len>580*sc)
            {
                start=last;axis=new V();Count=hard=0;previousLength=total=0;since=t;
            }
            else
            {
                if(Count>=2 && previousLength>0 && (len>previousLength*1.85||len<previousLength*.28))
                {Count=hard=0;total=0;}
                Middle=(last+start)*.5;Width=len;
                Count++;total+=duration;
                hard=len>=48*sc&&speed>1060*sc?hard+1:0;
                previousLength=len;
                start=last;since=t;
            }
            axis=delta.Unit(V.X);
            last=v;
            if(hard>=4)return 2;
            if(Count>=3 && total>=.40 && speed<=1060*sc && len<=260*sc)return 1;
            return 0;
        }
        if(stroke.Length>10*sc&&Math.Abs(stroke.Dot(axis))/stroke.Length<.52)
        {start=last=v;axis=new V();Count=hard=0;previousLength=total=0;since=t;}
        last=v;
        return 0;
    }
}
