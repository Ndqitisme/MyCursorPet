using System;

internal static class ReactionFlags
{
    public const int ClickSwat     = 1 << 0; // 1
    public const int ScrollRoll    = 1 << 1; // 2
    public const int ShakeDizzy    = 1 << 2; // 4
    public const int DragYarn      = 1 << 3; // 8
    public const int VolumeCall    = 1 << 4; // 16
    public const int BusySpin      = 1 << 5; // 32
    public const int PounceDrift   = 1 << 6; // 64
    public const int IdleQuirks    = 1 << 7; // 128
    public const int FootstepAudio = 1 << 8; // 256
    public const int All           = 0x1FF;

    public static int MigrateLegacyMask(int rawMask, bool isLegacy8Bit)
    {
        if (isLegacy8Bit)
        {
            int low = rawMask & 0xFF;
            return low == 0 ? 0 : (low | FootstepAudio);
        }
        return rawMask & All;
    }
}

// Desktop-independent input. x and y are pixels relative to the virtual
// desktop. The motion integrator converts to the ground plane exactly once.
internal struct FrameInput
{
    public double time,dt,x,y,width,height,unit,dpi,musicPeak;
    public double asideX,asideY; // where to stand relative to x,y; zero keeps the usual place beside the pointer
    public int press,scroll,volume,toy,idleToyMode,coat,disabledReactions;
    public bool grab,busy,reset,fastRest,toyReaction,allowSleep,typed,bongoOnType,wearGlasses,sweatDrop,safeClickClearance;
    public bool hasTapPoint,leftHeld,pointerText,pointerPrecise;
    public double tapX,tapY; // virtual desktop pixel coordinates where the real click landed
    public double socialTurn,socialTilt,socialSmile,socialEar; // micro glance/smile/ear response from squad while idle/sit
    public string demo,customBubble;
    public int key; // scan code of the key typed this frame, 0 when it must not be shown
    public string keyText;
    public bool keyHeld;
}

internal sealed partial class Kitten
{
    public readonly Pursuit path=new Pursuit();
    readonly Footwork feet=new Footwork();
    readonly ShakeDetector shakes=new ShakeDetector();
    readonly Random rng=new Random(Guid.NewGuid().GetHashCode());

    public Posture pose;
    public string state;
    public int hit;
    public bool voice,ball;
    public double x,y;

    Posture body,previous;
    V watch; // from the standing place back to the real pointer, so the eyes stay on it
    V restAnchor,centerOfPlay,jumpFrom,jumpTo,jumpSlideVel,driftSlideVel,spinSlideVel;
    double rest,age,blend,stride,slow,look,blink,pause,lookX,lookY;
    double busyAge,hold,heldTime,releaseTime,quietWheel,rollSpeed,rollPhase,scrollEnergy,step;
    double swatTime,tapDelay,calling=-1,queued,volume,stillTime;
    double earSpring,earVel,prevSpeed,peakCursorSpeed,gaitMix;
    double jumpDuration,jumpHeight,jumpYaw,pounceCooldown;
    double runApproachTime,idleQuirkCooldown,idleQuirkAt;
    double petCharge,petPhase,petLean,startleCooldown,sleepPeek,energy,pupilSmooth;
    double blinkTimer,nextBlink,blinkDur,earTwitchTimer,earTwitchNext,demoLock,sleepAtCur=12.5;
    double prevUnit,windSmooth,calmTime,playFrom,playFor,idleToyClock,idleToyFade;
    double snowPsychoClock,snowPsychoNext,snowPsychoDur,snowNoseClock,snowNoseNext;
    int snowMoodVariant;
    double driftCooldown,bongoHoldTime,bongoTapAge,pointerStill,placeStill;
    internal const double KeyboardHold=4; // seconds the keyboard stays out after the last key
    internal const double PointerSlack=6; // pixels at 96 dpi the mouse may tremble while the keyboard is out
    readonly Keyboard desk=new Keyboard();
    V pointerAnchor,place;
    int paw,pending,afterNext,rapidStreak,wheelSign,blinkKind,earTwitchSide,activeToy,activeIdleToy,activeCoat=Characters.Solalion;
    int driftSign=1,bongoSide=1;
    V activeTapGoal,pendingTapGoal,afterNextTapGoal,chainPawL,chainPawR,lastSwatFL,lastSwatFR;
    V tapFrom,tapTo,tapReturn,backFrom,backTo,tapCursorAnchor;
    double tapStartYaw,tapFace,tapTravelDur,backClock,backDur;
    bool hasActiveTapGoal,hasPendingTapGoal,hasAfterNextTapGoal,swatChained;
    bool tapStepping,tapAtTarget,steppingBack;
    string action,manual;
    double duration;
    bool initialized,standing,fastWake,clockwise,pouncePreview,jumpLaunched,quickRest,petWasSitting,driftPreview;
    bool approachActive,approachWillPounce,idleQuirkTried,idleQuirkPlaying;
    public const double AsideRadius=12;
    public const double AsideSlack=8; // a pet at rest does not get up for a place this little further away
    public const double SitRadius=108; // a pet that sits stays there while the pointer is no further than this
    public double CalmTime { get { return calmTime; } }
    public double StillTime { get { return stillTime; } }

    public void Reset(V point,V pixels,double time)
    {
        path.Reset(point);
        restAnchor=point;
        shakes.Clear(pixels,time);
        feet.Reset();
        action=state="idle";
        manual="";
        rest=age=stride=slow=look=blink=pause=lookX=lookY=0;
        busyAge=hold=heldTime=releaseTime=quietWheel=rollSpeed=rollPhase=scrollEnergy=step=0;
        swatTime=tapDelay=queued=volume=duration=stillTime=0;calling=-1;
        earSpring=earVel=prevSpeed=peakCursorSpeed=gaitMix=0;
        jumpFrom=jumpTo=point;jumpSlideVel=new V();driftSlideVel=spinSlideVel=new V();jumpDuration=.58;jumpHeight=44;jumpYaw=path.yaw;pounceCooldown=0;
        driftCooldown=0;driftSign=1;driftPreview=false;bongoHoldTime=bongoTapAge=0;bongoSide=1;pointerStill=placeStill=1;pointerAnchor=new V(double.NaN,0,0);desk.Reset();
        runApproachTime=0;idleQuirkCooldown=6;idleQuirkAt=0;
        petCharge=petPhase=petLean=startleCooldown=sleepPeek=pupilSmooth=0;energy=.85;
        blinkTimer=0;nextBlink=2.6;blinkDur=.18;blinkKind=0;
        earTwitchTimer=0;earTwitchNext=3.8;earTwitchSide=1;demoLock=0;
        windSmooth=0;calmTime=0;playFrom=11.5;playFor=16.0;idleToyClock=0;idleToyFade=0;activeIdleToy=IdleToys.Yarn;
        snowPsychoClock=0;snowPsychoNext=5.2;snowPsychoDur=2.1;snowNoseClock=0;snowNoseNext=1.6;
        paw=pending=afterNext=rapidStreak=0;
        activeTapGoal=pendingTapGoal=afterNextTapGoal=point;
        tapFrom=tapTo=tapReturn=backFrom=backTo=point;
        tapCursorAnchor=new V(double.NaN,0,0);
        chainPawL=lastSwatFL=new V(10,0,17);
        chainPawR=lastSwatFR=new V(-10,0,17);
        tapStartYaw=tapFace=path.yaw;
        tapTravelDur=backClock=backDur=0;
        hasActiveTapGoal=hasPendingTapGoal=hasAfterNextTapGoal=swatChained=false;
        tapStepping=tapAtTarget=steppingBack=false;
        blend=1;
        standing=fastWake=pouncePreview=jumpLaunched=petWasSitting=approachActive=approachWillPounce=idleQuirkTried=idleQuirkPlaying=ball=voice=false;
        previous=pose=body=Moves.Idle(0);
        initialized=true;
    }

    static bool IsAdvGesture(string a)
    {
        return a=="backflip"||a=="drift"||a=="stalk"||a=="chaseTail"||a=="waveHello"||
            a=="sneeze"||a=="bigYawn"||a=="bellyFlop"||a=="victoryDance"||a=="edgePeek"||
            a=="bongoPaws"||a=="heroHover";
    }

    void Change(string next,double seconds)
    {
        if(action==next)return;
        bool gaitShift=(action=="walk"&&next=="run")||(action=="run"&&next=="walk");
        if(gaitShift)
        {
            // Keep locomotion live through the continuous Walk->Trot->Gallop blendspace
            // instead of crossfading from a frozen snapshot!
            action=next;
            return;
        }
        previous=body;
        action=next;age=0;blend=seconds;
        if(next=="walk"||next=="run")
        {
            stride=feet.AlignStride(next=="run",body);
            gaitMix=next=="run"?1:0;
        }
        if(next=="roll")rollPhase=rollSpeed=quietWheel=scrollEnergy=0;
        if(next=="wake"||next=="roll"||next=="purr360"||next=="spinFall"||next=="pounce"||next=="earScratch"||next=="peekBug"||next=="startle"||IsAdvGesture(next))
            feet.Reset();
    }

    static int PawKey(string name)
    {
        return name=="pawLeft"?1:name=="pawRight"?2:name=="pawBoth"?3:0;
    }

    void StartPounce(V targetPoint,bool preview)
    {
        pouncePreview=preview;
        jumpLaunched=false;
        jumpFrom=path.center;
        // Carry a gentle fraction of current running velocity into the crouch brake
        V cv=path.ChaseVelocity;
        double cvLen=cv.Length;
        jumpSlideVel=preview||cvLen<1?new V():cv*(Math.Min(240,cvLen*.45)/cvLen);
        if(preview)
        {
            jumpYaw=path.yaw;
            jumpTo=path.center;
            jumpDuration=.66;
            jumpHeight=44;
        }
        else
        {
            V delta=targetPoint-path.center;
            jumpYaw=Math.Atan2(delta.x,delta.z);
            V goal=targetPoint-Pursuit.Forward(jumpYaw)*path.RestRadius;
            V spanVec=goal-jumpFrom;
            double vis=Pursuit.Visible(spanVec);
            double maxSpan=380;
            if(vis>maxSpan)goal=jumpFrom+spanVec*(maxSpan/vis);
            jumpTo=goal;
            double span=Pursuit.Visible(jumpTo-jumpFrom);
            jumpDuration=Ease.Bound(.54+span*.00028,.56,.66);
            jumpHeight=Ease.Bound(38+span*.036,38,52);
        }
        path.pivoting=false;
        Change("pounce",.08);
        age=0;
    }

    void Demo(ref FrameInput f,V point)
    {
        string name=f.demo;
        if(string.IsNullOrEmpty(name))return;
        manual="";
        idleQuirkPlaying=false;
        driftPreview=false;
        int hand=PawKey(name);
        if(hand!=0){f.press=hand;return;}
        if(name=="meow"){f.volume=1;return;}
        if(name=="roll"){f.scroll=240;demoLock=1.0;return;}
        if(name=="pet")
        {
            manual="pet";
            duration=2.4;
            demoLock=2.0;
            petPhase=0;
            petCharge=1.5;
            petWasSitting=action=="sit"||action=="lieDown"||action=="sleep";
            Change("pet",.16);
            age=0;
            return;
        }
        if(name=="pounce")
        {
            manual="pounce";
            duration=.66;
            demoLock=.66;
            StartPounce(point,true);
            return;
        }
        if(name=="purr360"||name=="spinFall")
        {
            centerOfPlay=point;
            clockwise=false;
            spinSlideVel=new V();
            demoLock=name=="spinFall"?3.6:2.4;
            Change(name,.12);
            age=0;
            path.pivoting=false;
            return;
        }
        if(name=="playToy")
        {
            manual="playToy";
            duration=8.0;
            demoLock=2.4;
            activeIdleToy=IdleToys.PickReal(f.idleToyMode==IdleToys.None?IdleToys.Yarn:f.idleToyMode,rng);
            idleToyClock=0;
            Change("playToy",.20);
            age=0;
            return;
        }
        if(name=="drift")
        {
            driftPreview=true;
            driftSign=1;
            manual="drift";
            duration=.72;
            demoLock=.72;
            path.pivoting=false;
            Change("drift",.06);
            age=0;
            return;
        }
        if(name=="bongoPaws")
        {
            manual="bongoPaws";
            duration=2.20;
            demoLock=1.8;
            path.pivoting=false;
            Change("bongoPaws",.12);
            age=0;
            return;
        }
        if(IsAdvGesture(name))
        {
            manual=name;
            duration=name=="backflip"?1.15:name=="stalk"?2.40:name=="chaseTail"?2.50:
                name=="waveHello"?2.10:name=="sneeze"?1.75:name=="bigYawn"?2.90:
                name=="bellyFlop"?2.65:name=="victoryDance"?2.50:name=="edgePeek"?2.40:2.50;
            double bl=name=="backflip"?.08:name=="chaseTail"?.10:name=="sneeze"?.10:
                name=="bellyFlop"?.12:name=="victoryDance"?.14:
                (name=="bigYawn"||name=="edgePeek")?.18:.16;
            demoLock=Math.Min(duration,1.8);
            fastWake=false;
            path.pivoting=false;
            Change(name,bl);
            age=0;
            return;
        }
        manual=name;
        duration=name=="wake"?2.8:name=="wash"?2.45:name=="knead"?2.65:
            name=="earScratch"?2.35:name=="peekBug"?2.75:name=="startle"?.58:
            name=="lieDown"?2.1:name=="sleep"?4.3:name=="stretch"?2.4:3;
        // Grace period so moving the mouse out of Studio to watch the pet does NOT cancel the triggered action!
        demoLock=Math.Min(duration,1.8);
        fastWake=false;
        Change(name=="stretch"?"idle":name,name=="sit"?.34:.18);
        age=0;
    }

    // Still on its way: the resting clock waits, and no resting pose is taken before it arrives.
    bool Travelling { get { return action=="walk"||action=="run"||path.curb>18; } }

    void TrackGait(double dt)
    {
        bool run=action=="run",walking=action=="walk";
        double speed=path.curb;
        double targetMix=Ease.Ramp(speed,255,435);
        // Smooth, unhurried gear-shift (~0.35s) between Walk -> Trot/Canter -> Gallop
        gaitMix=Ease.Mix(gaitMix,targetMix,Ease.Follow(targetMix>gaitMix?5.4:4.6,dt));
        slow=speed<9?slow+dt:0;
        if(gaitMix>.38)Change("run",0);
        else if((run&&gaitMix<.22)||(!run&&!walking&&speed>18)||path.pivoting)Change("walk",.16);
        else if(!run&&(!walking||slow>.06))Change("idle",.20);
    }
    Posture Gait(double dt,bool run)
    {
        bool demo=manual=="walk"||manual=="run";
        double g=steppingBack?0:(demo?(run?1:0):gaitMix);
        double length=Ease.Mix(40,100,g);
        double target=length*Ease.Mix(2.4,2.9,g);
        double stretch=demo?1:Ease.Bound(path.speed/target,1,Ease.Mix(1.22,1.32,g)+.42*Math.Pow(Math.Sin(path.yaw),4));
        double v=path.travel.Dot(Pursuit.Forward(path.yaw));
        if(steppingBack)
            v=-Math.Max(Math.Abs(v),path.travel.Length*.72);
        double rate=demo?target/length:v/(length*stretch);
        double minRate=Ease.Mix(-3.5,1.6,Ease.Ramp(g,.35,.85));
        double maxRate=Ease.Mix(3.6,4.6,g);
        rate=Ease.Bound(rate,minRate,maxRate);
        stride=Ease.Fraction(stride+dt*rate);
        if(activeCoat==Characters.Snowball)
            return Moves.SnowballHop(g,stride);
        return Moves.Locomotion(g,stride,length*stretch);
    }

    static bool InTapBounds(V pos,double width,double height,double unit)
    {
        if(width<=0||height<=0)return true;
        double w=width/unit,h=height/unit;
        if(w<=72.0||h<=96.0)return false;
        double sy=pos.z*Axes.Below;
        return pos.x>=36.0&&pos.x<=w-36.0&&sy>=82.0&&sy<=h-14.0;
    }

    static double ClampTapFace(V delta,double fallbackYaw)
    {
        if(delta.Squared<=1e-4)return Ease.Bound(fallbackYaw,-1.32,1.32);
        if(Math.Abs(delta.x)<1e-3&&delta.z<0)
            return fallbackYaw<0?-1.32:1.32;
        return Ease.Bound(Math.Atan2(delta.x,delta.z),-1.32,1.32);
    }

    bool TryPlanTapStep(V goal,double width,double height,double unit,out double face,out V to)
    {
        V from=path.center;
        V delta=goal-from;
        face=ClampTapFace(delta,path.yaw);
        to=goal-Pursuit.Forward(face)*Pursuit.Radius;
        if(Pursuit.Visible(to-from)<=420.0&&InTapBounds(to,width,height,unit))
            return true;
        double altFace=-face;
        V altTo=goal-Pursuit.Forward(altFace)*Pursuit.Radius;
        if(Pursuit.Visible(altTo-from)<=420.0&&InTapBounds(altTo,width,height,unit))
        {
            face=altFace;
            to=altTo;
            return true;
        }
        return false;
    }

    void BeginTapStepIfNeeded(V goal,V pixels,bool preserveReturn,double width,double height,double unit)
    {
        double dist=(goal-path.center).Length;
        if(dist<=Pursuit.Radius+6.0)
        {
            if(!preserveReturn)
            {
                tapStepping=false;
                tapAtTarget=false;
            }
            return;
        }
        double face;
        V to;
        if(!TryPlanTapStep(goal,width,height,unit,out face,out to))
        {
            if(!preserveReturn)
            {
                tapStepping=false;
                tapAtTarget=false;
            }
            return;
        }
        if(!preserveReturn)
        {
            tapReturn=steppingBack?backTo:path.center;
            tapCursorAnchor=pixels;
        }
        steppingBack=false;
        tapFrom=path.center;
        tapTo=to;
        tapStartYaw=path.yaw;
        tapFace=face;
        double visDist=Pursuit.Visible(tapTo-tapFrom);
        double baseWind=0.4*(paw==3?0.52:0.42);
        tapTravelDur=Math.Max(baseWind,Ease.Bound(0.10+visDist/940.0,0.14,0.38));
        tapStepping=true;
        tapAtTarget=false;
        path.pivoting=false;
        if(action!="walk"&&action!="run")
            Change("walk",.10);
    }

    void StartStepBack(V point,double width,double height,double unit)
    {
        V goal=tapReturn;
        if((point-goal).Length>path.RestRadius+AsideSlack+4.0)
        {
            double backFace=ClampTapFace(point-path.center,path.yaw);
            goal=point-Pursuit.Forward(backFace)*path.RestRadius;
        }
        if(width>0&&height>0)
        {
            double maxX=width/unit,maxY=height/unit;
            if(maxX>72.0&&maxY>96.0)
            {
                goal.x=Ease.Bound(goal.x,36.0,maxX-36.0);
                goal.z=Ease.Bound(goal.z,82.0/Axes.Below,(maxY-14.0)/Axes.Below);
            }
        }
        double vis=Pursuit.Visible(goal-path.center);
        if(vis<6.0)return;
        backFrom=path.center;
        backTo=goal;
        backClock=0;
        backDur=Ease.Bound(vis/340.0,0.24,0.72);
        steppingBack=true;
        gaitMix=0;
        Change("walk",.12);
    }

    void UpdateManualTravel(V prevC,double dt,bool allowRun)
    {
        path.travel=(path.center-prevC)/Math.Max(.001,dt);
        V tangent=Pursuit.Right(path.yaw),normal=Pursuit.Forward(path.yaw);
        double v=path.travel.Dot(normal),sideway=.45*path.travel.Dot(tangent);
        double inst=Math.Sqrt(v*v+sideway*sideway);
        if(!allowRun)inst=Math.Max(inst,path.travel.Length*.72);
        path.speed=Ease.Mix(path.speed,inst,Ease.Follow(1/.045,dt));
        path.curb=path.speed*Math.Sqrt(normal.x*normal.x+.72*.72*normal.z*normal.z);
        if(allowRun)
        {
            double targetMix=Ease.Ramp(path.curb,270,460);
            gaitMix=Ease.Mix(gaitMix,targetMix,Ease.Follow(6.0,dt));
            if(gaitMix>.42)Change("run",0);
            else if(action!="walk")Change("walk",.10);
        }
        else
        {
            gaitMix=0;
            if(action!="walk")Change("walk",.12);
        }
    }

    void ClearTapState()
    {
        paw=pending=afterNext=hit=0;
        hasActiveTapGoal=hasPendingTapGoal=hasAfterNextTapGoal=false;
        swatChained=false;
        tapStepping=tapAtTarget=steppingBack=false;
    }

    void Tap(int button,V tapTarget,V pixels,V point,double dt,double width,double height,double unit,bool allowLunge,bool canStepBack,bool cursorMovedSinceTap)
    {
        hit=0;
        tapDelay+=dt;
        if(paw==0&&tapDelay>0.55)rapidStreak=0;
        if(button!=0)
        {
            if(paw==0)
            {
                paw=button;
                activeTapGoal=tapTarget;
                hasActiveTapGoal=true;
                pending=afterNext=0;
                hasPendingTapGoal=hasAfterNextTapGoal=false;
                swatTime=0;
                swatChained=false;
                rapidStreak=tapDelay<0.55?Math.Min(6,rapidStreak+1):1;
                tapDelay=0;
                if(allowLunge)BeginTapStepIfNeeded(tapTarget,pixels,false,width,height,unit);
            }
            else if(paw!=3&&(button|paw)==3&&swatTime<0.20&&tapDelay<0.039)
            {
                paw=3;
                activeTapGoal=V.Mix(activeTapGoal,tapTarget,0.5);
                hasActiveTapGoal=true;
                tapDelay=0;
            }
            else
            {
                if(pending==0)
                {
                    pending=button;
                    pendingTapGoal=tapTarget;
                    hasPendingTapGoal=true;
                    rapidStreak=Math.Min(6,rapidStreak+1);
                }
                else if(pending!=3&&(pending|button)==3&&tapDelay<0.039)
                {
                    pending=3;
                    pendingTapGoal=V.Mix(pendingTapGoal,tapTarget,0.5);
                    hasPendingTapGoal=true;
                }
                else
                {
                    afterNext=button;
                    afterNextTapGoal=tapTarget;
                    hasAfterNextTapGoal=true;
                    rapidStreak=Math.Min(6,rapidStreak+1);
                }
                tapDelay=0;
            }
        }
        if(paw==0)return;
        bool burst=afterNext!=0||(pending!=0&&rapidStreak>=3);
        double baseDur=paw==3?0.52:0.42;
        double tempo=1.0;
        if(burst)
            tempo=afterNext!=0
                ?Ease.Bound(2.20+Math.Max(0,rapidStreak-2)*0.25,2.20,3.00)
                :Ease.Bound(1.75+Math.Max(0,rapidStreak-3)*0.25,1.75,2.40);
        else if(pending!=0)
            tempo=1.65;

        double stepRate;
        if(swatTime<0.4&&tapStepping&&tapTravelDur>0.4*baseDur)
            stepRate=(0.4/tapTravelDur)*(burst?Math.Min(tempo,1.85):1.0);
        else
            stepRate=(1.0/baseDur)*(swatTime>=0.4?1.25:1.0)*tempo;

        double old=swatTime;
        swatTime+=dt*stepRate;
        if(old<0.4&&swatTime>=0.4)
        {
            hit=paw;
            // Keep the impact frame squarely inside the full-extension contact window even on coarse 30 Hz steps.
            if(swatTime>0.52)swatTime=0.52;
        }
        double chainAt=burst?0.54:0.72;
        if(pending!=0&&swatTime>=chainAt&&hit==0)
        {
            chainPawL=lastSwatFL;
            chainPawR=lastSwatFR;
            swatChained=true;
            paw=pending;
            activeTapGoal=hasPendingTapGoal?pendingTapGoal:tapTarget;
            hasActiveTapGoal=true;
            pending=afterNext;
            pendingTapGoal=afterNextTapGoal;
            hasPendingTapGoal=hasAfterNextTapGoal;
            afterNext=0;
            hasAfterNextTapGoal=false;
            swatTime=0;
            bool wasLunge=tapStepping||tapAtTarget;
            if(allowLunge)BeginTapStepIfNeeded(activeTapGoal,pixels,wasLunge,width,height,unit);
        }
        else if(swatTime>=1.0&&pending==0&&hit==0)
        {
            bool wasLunge=tapStepping||tapAtTarget;
            paw=0;
            swatTime=0;
            swatChained=false;
            hasActiveTapGoal=false;
            tapStepping=false;
            tapAtTarget=false;
            if(wasLunge&&canStepBack&&!cursorMovedSinceTap)
                StartStepBack(point,width,height,unit);
        }
    }

    void Strike(ref Posture p,V tapTarget,double weight)
    {
        bool customSwat=activeCoat==Characters.Snowball||activeCoat==Characters.Chloe||activeCoat==Characters.Rakko;
        if(activeCoat==Characters.Snowball)
        {
            Moves.SnowballKarateSwat(ref p,paw,swatTime,path.yaw,weight);
        }
        else if(activeCoat==Characters.Chloe)
        {
            Moves.ChloeLazySwat(ref p,paw,swatTime,path.yaw,weight);
        }
        else if(activeCoat==Characters.Rakko)
        {
            Moves.RakkoWarriorSwat(ref p,paw,swatTime,path.yaw,weight);
        }
        else
        {
            Moves.Swat(ref p,paw,swatTime,path.yaw,weight);
            if(activeCoat==Characters.Gidget)
            {
                // Fierce protective Pomeranian karate-queen glare when swatting!
                double gFierce=Ease.Window(swatTime,.04,.22,.72,.94);
                p.slopExpr=Math.Max(p.slopExpr,gFierce);
                p.earL+=.22*gFierce; p.earR+=.22*gFierce;
            }
        }
        {
            double win=Ease.Window(swatTime,.16,.40,.55,.83);
            if(win>0)
            {
                if(activeCoat==Characters.Snowball&&paw==3&&hasActiveTapGoal)
                    p.offset.y*=1.0-0.65*win;
                double squish=Ease.Bound(p.scale,.68,1.32);
                double wide=1.0/Math.Sqrt(squish);
                V forward=Pursuit.Forward(path.yaw+p.yaw);
                V side=Pursuit.Right(path.yaw+p.yaw);
                V curLocal=paw==2?p.fr:paw==1?p.fl:(p.fl+p.fr)*.5;
                double nextLocalY=Ease.Mix(curLocal.y,0.0,win);
                double wantWorldX=tapTarget.x-path.center.x-p.offset.x;
                double wantWorldZ=tapTarget.z-path.center.z-p.offset.z+(nextLocalY*squish+p.offset.y)*(Axes.Across/Axes.Below);
                V curWorld=side*(curLocal.x*wide)+forward*(curLocal.z*wide);
                V deltaWorld=new V(wantWorldX-curWorld.x,0,wantWorldZ-curWorld.z);
                double maxReach=customSwat?(hasActiveTapGoal?64.0:36.0):(hasActiveTapGoal?34.0:26.0);
                double dLen=deltaWorld.Length;
                if(dLen>maxReach)deltaWorld*=maxReach/dLen;
                V corr=new V((deltaWorld.Dot(side)/wide)*win,(0.0-curLocal.y)*win,(deltaWorld.Dot(forward)/wide)*win);
                if(paw!=2)p.fl+=corr;
                if(paw!=1)p.fr+=corr;
            }
        }
        if(swatChained&&swatTime<0.24)
        {
            double seam=1.0-Ease.Smooth(swatTime/0.24);
            p.fl=V.Mix(p.fl,chainPawL,seam);
            p.fr=V.Mix(p.fr,chainPawR,seam);
        }
        lastSwatFL=p.fl;
        lastSwatFR=p.fr;
    }


    void Aim(ref Posture p,double dt,double weight)
    {
        V aimTarget=(paw!=0&&hasActiveTapGoal)?activeTapGoal:(path.cursor+watch);
        V aim=aimTarget+path.velocity*.12-path.center;
        double yaw=Ease.Delta(Math.Atan2(aim.x,aim.z)-path.yaw);
        double gaze=Ease.Bound(yaw,-.85,.85);
        double attention=Ease.Follow(18,dt);
        look=Ease.Mix(look,gaze,attention);
        lookX=Ease.Mix(lookX,Ease.Bound((yaw-look)*2.4+.33*look,-1,1),attention);
        lookY=Ease.Mix(lookY,Ease.Bound((aim.Length-42)*.013,-.6,.6),attention);
        p.look.x+=look*weight;
        p.gazeX+=lookX*weight;p.gazeY+=lookY*weight;
    }
    void OverlayVoice(int key,double dt)
    {
        voice=false;
        if(key!=0)queued=key;
        if(queued!=0&&action!="spinFall"&&action!="purr360"&&action!="roll"&&action!="wake")
        {
            volume=queued==-2?.2:queued<0?.57:1;
            calling=0;voice=true;queued=0;
            if(Math.Cos(path.yaw)<.15 && path.screenSpeed<30)
                path.Pivot(path.yaw>=0?.78:-.78,330/Pursuit.Radius);
        }
        if(calling>=0)
        {
            calling+=dt;
            if(calling>1.1)calling=-1;
        }
    }
    static V Plane(V raw,double unit)
    {
        return new V(raw.x/unit,0,raw.z/(unit*Axes.Below));
    }

    void Direct(ref FrameInput f,V pixels,V point,V tapTargetPlane,double dt)
    {
        int disabled=f.fastRest?0:(f.disabledReactions&ReactionFlags.All);
        bool allowClick=(disabled&ReactionFlags.ClickSwat)==0;
        bool allowScroll=(disabled&ReactionFlags.ScrollRoll)==0;
        bool allowShake=(disabled&ReactionFlags.ShakeDizzy)==0;
        bool allowDrag=(disabled&ReactionFlags.DragYarn)==0;
        bool allowVol=(disabled&ReactionFlags.VolumeCall)==0;
        bool allowBusy=(disabled&ReactionFlags.BusySpin)==0;
        bool allowPounce=(disabled&ReactionFlags.PounceDrift)==0;
        bool allowQuirks=(disabled&ReactionFlags.IdleQuirks)==0;

        // Filter live inputs before eventNow/Demo so disabled reactions stay off
        // while manual Studio demos injected by Demo(ref f, point) still run cleanly.
        if(!allowClick)f.press=0;
        if(!allowScroll)f.scroll=0;
        if(!allowDrag)f.grab=false;
        if(!allowVol)f.volume=0;
        if(!allowBusy)f.busy=false;

        bool stepAside=f.asideX!=0||f.asideY!=0;
        bool clearance=f.safeClickClearance&&!stepAside;
        if(f.fastRest)path.RestRadius=Pursuit.Radius;
        else if(stepAside)path.RestRadius=AsideRadius;
        else if(clearance)path.RestRadius=Pursuit.Radius*1.62;
        else if(path.RestRadius>55.0||path.RestRadius==AsideRadius)path.RestRadius=Pursuit.Radius;

        double unit=f.unit>0?f.unit:1;
        double curCatX=path.center.x*unit;
        double curCatY=path.center.z*unit*Axes.Below;
        double hoverX=(pixels.x-curCatX)/unit;
        double hoverY=(pixels.z-(curCatY-24*unit))/unit;
        double hoverDist=Math.Sqrt(hoverX*hoverX+hoverY*hoverY);
        // Generous elliptical body/head petting zone (head, ears & back) with exit hysteresis
        bool inPetZone=(hoverX*hoverX)/(46.0*46.0)+(hoverY*hoverY)/(40.0*40.0)<=1.0;
        bool inPetExit=(hoverX*hoverX)/(60.0*60.0)+(hoverY*hoverY)/(52.0*52.0)<=1.0;
        double visibleGap=Pursuit.Visible(point-path.center);
        if(stepAside&&visibleGap>path.RestRadius+AsideSlack)inPetZone=inPetExit=false; // still on its way: do not settle under the pointer
        double restMove=Pursuit.Visible(point-restAnchor);

        bool eventNow=f.grab||f.press!=0||f.scroll!=0||f.volume!=0;
        bool restingSleep=action=="sleep"||action=="lieDown";
        // Close-range personal deadzone: when cursor moves smoothly into/around the kitten's
        // immediate space (e.g. reaching over to pet its head), hold the body still and track
        // with eyes/head instead of dodging or backing away, while still letting a walking cat
        // finish approaching a distant stopped cursor!
        double safeExtra=(!f.fastRest&&clearance)?(path.RestRadius-Pursuit.Radius):0;
        bool tooCloseForSafe=!f.fastRest&&clearance&&(point-path.center).Length<path.RestRadius-1.5&&!inPetZone;
        bool inDeadzone=!f.fastRest&&!eventNow&&!path.pivoting&&!idleQuirkPlaying&&!tooCloseForSafe&&(
            (inPetZone&&path.screenSpeed<560)||
            ((action=="idle"||action=="sit"||action=="loading")&&visibleGap<path.RestRadius+(stepAside?AsideSlack:28)&&path.screenSpeed<480)||
            (action=="walk"&&visibleGap<=path.RestRadius+2&&path.screenSpeed<480));
        bool sitWatch=!f.fastRest&&action=="sit"&&!eventNow&&!idleQuirkPlaying&&!tooCloseForSafe&&visibleGap<(stepAside?path.RestRadius+AsideSlack:SitRadius+safeExtra);
        bool moved=f.fastRest?restMove>2.5:(restingSleep?(!inPetZone&&restMove>34):(!sitWatch&&!inDeadzone&&restMove>2.5));
        // Tiny accidental mouse nudge while sleeping triggers a lazy ear-twitch & eye-slit peek without yanking awake!
        if(!f.fastRest&&restingSleep&&!eventNow&&restMove>2.5&&restMove<=34&&path.screenSpeed>12)
            sleepPeek=1;
        sleepPeek=Math.Max(0,sleepPeek-dt*1.15);
        startleCooldown=Math.Max(0,startleCooldown-dt);
        demoLock=Math.Max(0,demoLock-dt);

        if((moved&&demoLock<=0)||eventNow)
        {
            restAnchor=point;
            if(action!="roll")path.pivoting=false;
            bool liveDrift=action=="drift"&&!driftPreview;
            if(action!="pounce"&&action!="startle"&&!liveDrift&&demoLock<=0)
            {
                if(manual!=""&&IsAdvGesture(action))
                {
                    driftPreview=false;
                    Change("idle",.16);
                }
                manual="";
            }
            if(idleQuirkPlaying)
            {
                idleQuirkPlaying=false;
                Change("idle",.15);
            }
            if(restingSleep&&f.scroll==0&&demoLock<=0)
            {
                fastWake=true;
                shakes.Clear(pixels,f.time);
                Change("wake",.3);
            }
        }
        pounceCooldown=Math.Max(0,pounceCooldown-dt);
        driftCooldown=Math.Max(0,driftCooldown-dt);
        idleQuirkCooldown=Math.Max(0,idleQuirkCooldown-dt);
        peakCursorSpeed=Math.Max(path.screenSpeed,peakCursorSpeed*Math.Exp(-dt*4.5));
        busyAge=f.busy?busyAge+dt:0;
        Demo(ref f,point);
        if(manual!=""&&age>=duration)
        {
            if(manual=="pet")petCharge=0;
            bool wasAdv=IsAdvGesture(action);
            manual="";
            driftPreview=false;
            if(idleQuirkPlaying)
            {
                idleQuirkPlaying=false;
                Change("sit",.24);
            }
            else if(wasAdv)
            {
                Change("idle",.18);
            }
        }
        if(!allowQuirks&&idleQuirkPlaying)
        {
            idleQuirkPlaying=false;
            manual="";
            Change("sit",.20);
        }
        bool pouncing=action=="pounce";
        bool startling=action=="startle";
        bool playing=action=="spinFall"||action=="purr360";
        bool drifting=action=="drift";
        bool bongo=action=="bongoPaws";
        bool adv=IsAdvGesture(action);
        // Gentle petting / head-scritch detector: stroking slowly over the kitten's head/back
        // melts it into a blissful purr; deadzone keeps the kitten still while your cursor approaches!
        bool canPet=!f.fastRest&&!playing&&!pouncing&&!startling&&!adv&&!f.grab&&f.press==0&&f.scroll==0&&
            action!="roll"&&action!="wake"&&shakes.Count<2&&(manual==""||idleQuirkPlaying);
        bool stroking=canPet&&(action=="pet"?inPetExit:inPetZone)&&path.screenSpeed>=12&&path.screenSpeed<=(action=="pet"?360:320);
        if(stroking)
        {
            petCharge=Math.Min(1.5,petCharge+dt*3.4);
            double sideLocal=(point-path.center).Dot(Pursuit.Right(path.yaw))/22.0;
            petLean=Ease.Mix(petLean,Ease.Bound(sideLocal,-1,1),Ease.Follow(8,dt));
        }
        else
        {
            double decay=action=="pet"&&canPet&&inPetExit?.75:2.8;
            petCharge=Math.Max(0,petCharge-dt*decay);
        }
        if(action!="pet"&&petCharge>=.65&&canPet)
        {
            petWasSitting=action=="sit"||action=="lieDown"||action=="sleep";
            idleQuirkPlaying=false;
            manual="";
            petPhase=0;
            path.pivoting=false;
            Change("pet",.20);
        }
        if(action=="pet")
        {
            petPhase+=dt;
            if(manual!="pet"&&(petCharge<=.10||!canPet))
                Change(petWasSitting?"sit":"idle",.26);
        }
        bool petting=action=="pet";
        // Rare authentic startled mini-hop when cursor darts straight onto a resting kitten at extreme speed
        if(!f.fastRest&&!playing&&!pouncing&&!petting&&!startling&&!adv&&startleCooldown<=0&&!eventNow&&
            (action=="idle"||action=="sit"||action=="lieDown"||(action=="walk"&&age<.20))&&
            hoverDist<32&&path.screenSpeed>1850&&manual==""&&shakes.Count<2)
        {
            startleCooldown=12.0;
            petCharge=0;
            path.pivoting=false;
            Change("startle",.05);
            age=0;
            startling=true;
        }
        if(startling&&age>=.58)
        {
            Change("idle",.18);
            startling=false;
        }
        if(!allowShake)shakes.Clear(pixels,f.time);
        else if(playing||pouncing||startling||adv||f.scroll!=0||f.grab||manual!=""||(petting&&path.screenSpeed<360))shakes.Clear(pixels,f.time,.16);
        int shake=allowShake?shakes.Push(pixels,f.time,f.dpi>0?f.dpi:1.0):0;
        if(shake>0&&!playing&&!pouncing&&!startling&&!adv)
        {
            petCharge=0;
            Change(shake==2?"spinFall":"purr360",.14);
            centerOfPlay=Plane(shakes.Middle,unit);
            clockwise=shakes.Turn>0;
            spinSlideVel=path.ChaseVelocity;
            if(spinSlideVel.Length>300)spinSlideVel=spinSlideVel.Unit(V.Z)*300;
            path.pivoting=false;
            playing=true;
            petting=false;
        }
        if(action=="spinFall"&&age>=3.6 || action=="purr360"&&
            (age>=2.6 || (demoLock<=0 && Pursuit.Visible(point-centerOfPlay)>175) || f.press!=0||f.grab))
        {
            Change("idle",.18);
            playing=false;
            releaseTime=.25;
        }
        if(pouncing)
        {
            double u=Ease.Limit(age/Math.Max(.1,jumpDuration));
            if(!pouncePreview)
            {
                if(u<.26)
                {
                    // Gentle braking slide into hunter crouch (no sudden dead freeze!)
                    double slideDecay=1-u/.26;
                    path.center+=jumpSlideVel*(slideDecay*dt);
                    V delta=point-path.center;
                    if(delta.Squared>4)jumpYaw=Math.Atan2(delta.x,delta.z);
                }
                else if(u<=.78)
                {
                    if(!jumpLaunched)
                    {
                        jumpLaunched=true;
                        jumpFrom=path.center;
                        V delta=point-jumpFrom;
                        if(delta.Squared>4)jumpYaw=Math.Atan2(delta.x,delta.z);
                        V goal=point-Pursuit.Forward(jumpYaw)*path.RestRadius;
                        V spanVec=goal-jumpFrom;
                        double vis=Pursuit.Visible(spanVec);
                        if(vis>380)goal=jumpFrom+spanVec*(380/vis);
                        jumpTo=goal;
                    }
                    else if(u<.52)
                    {
                        // Subtle aim correction only in early ascent; stay ballistic afterward
                        V delta=point-jumpFrom;
                        double liveYaw=delta.Squared>4?Math.Atan2(delta.x,delta.z):jumpYaw;
                        V liveGoal=point-Pursuit.Forward(liveYaw)*path.RestRadius;
                        V spanVec=liveGoal-jumpFrom;
                        double vis=Pursuit.Visible(spanVec);
                        if(vis>380)liveGoal=jumpFrom+spanVec*(380/vis);
                        jumpTo=V.Mix(jumpTo,liveGoal,Ease.Follow(2.2,dt));
                        V dir=jumpTo-jumpFrom;
                        if(dir.Squared>4)jumpYaw=Math.Atan2(dir.x,dir.z);
                    }
                    double s=Ease.Limit((u-.26)/.52);
                    // True ballistic horizontal curve: energetic launch, natural gentle deceleration
                    double flight=1-Math.Pow(1-s,1.32);
                    path.center=V.Mix(jumpFrom,jumpTo,flight);
                }
                else
                {
                    // Soft forward landing carry-through (no brick-wall dead stop)
                    V remVec=point-Pursuit.Forward(jumpYaw)*path.RestRadius-path.center;
                    double remVis=Pursuit.Visible(remVec);
                    if(remVis>8)
                    {
                        double decay=1-Ease.Limit((u-.78)/.22);
                        double carry=Math.Min(remVis/Math.Max(.02,dt),190*decay);
                        path.center+=remVec*(carry*dt/Math.Max(.001,remVec.Length));
                    }
                }
                path.yaw+=Ease.Delta(jumpYaw-path.yaw)*Ease.Follow(20,dt);
            }
            if(age>=jumpDuration)
            {
                bool keepRunning=false;
                if(!pouncePreview)
                {
                    double rem=Pursuit.Visible(point-path.center);
                    double keepRunDist=(!f.fastRest&&clearance)?(path.RestRadius+38.0):80.0;
                    keepRunning=rem>keepRunDist;
                    V exitVel=Pursuit.Forward(jumpYaw)*(keepRunning?Math.Min(680,rem*2.2):35);
                    path.LandAt(path.center,jumpYaw,exitVel);
                }
                pouncePreview=false;
                jumpLaunched=false;
                bool preyToy=activeToy==CursorToys.Laser||activeToy==CursorToys.Mouse||activeToy==CursorToys.Sword;
                pounceCooldown=(preyToy?2.4:3.5)+rng.NextDouble()*(preyToy?1.5:2.0);
                peakCursorSpeed=0;
                approachActive=false;
                runApproachTime=0;
                manual="";
                if(keepRunning)
                {
                    gaitMix=.85;
                    Change("run",.10);
                }
                else
                {
                    gaitMix=0;
                    Change("idle",.12);
                }
                pouncing=false;
            }
        }
        if(f.scroll!=0 && !playing && !pouncing && !petting && !startling && !adv)
        {
            bool wasRolling=action=="roll";
            if(!wasRolling)Change("roll",.117);
            quietWheel=0;
            scrollEnergy=Math.Min(1,scrollEnergy+Math.Abs(f.scroll)/360.0);
            int nextSign=f.scroll>0?1:-1;
            if(!wasRolling||nextSign!=wheelSign)
            {
                wheelSign=nextSign;
                if(path.screenSpeed<35)path.Pivot(-wheelSign*1.135,260/Pursuit.Radius);
            }
        }
        if(action=="roll")
        {
            quietWheel+=dt;
            scrollEnergy=Math.Max(0,scrollEnergy-dt*2.4);
            double settleWait=f.fastRest?.16:.26;
            double speed=quietWheel>settleWait?2.55:1.55+scrollEnergy*1.35;
            rollSpeed=Ease.Mix(rollSpeed,speed,Ease.Follow(10,dt));
            double next=rollPhase+rollSpeed*dt;
            if(quietWheel>settleWait && Math.Floor(next+.1)>Math.Floor(rollPhase+.1))
            {
                Change("idle",.255);pause=.255;
            }
            rollPhase=next;
        }
        if(!allowVol&&f.volume==0)queued=0;
        OverlayVoice(f.volume,dt);
        bool willHold=(f.grab||manual=="stretch")&&!playing&&!pouncing&&!petting&&!startling&&!adv;
        // The keyboard comes out for typing and goes away as soon as the mouse is used.
        if(double.IsNaN(pointerAnchor.x))pointerAnchor=pixels;
        bool pointerMoved=(pixels-pointerAnchor).Length>(bongo?PointerSlack:1.5)*(f.dpi>0?f.dpi:1);
        if(pointerMoved||!bongo)
        {
            pointerStill=pointerMoved?0:pointerStill+dt;
            if(pointerMoved)pointerAnchor=pixels;
        }
        // On its way to another place it arrives first, or the keyboard would come out and go away again mid-walk.
        placeStill=(watch-place).Length>.01?0:placeStill+dt;
        place=watch;
        bool settled=bongo||pointerStill>.25&&placeStill>.25&&(path.curb<9||visibleGap<=path.RestRadius+(stepAside?AsideSlack:40));
        if(!f.fastRest&&f.bongoOnType&&f.typed&&settled&&!pointerMoved&&!playing&&!pouncing&&!startling&&!willHold&&
            action!="roll"&&(manual==""||idleQuirkPlaying)&&(!adv||action=="bongoPaws"||idleQuirkPlaying))
        {
            idleQuirkPlaying=false;
            manual="";
            driftPreview=false;
            bongoSide=desk.Press(f.key,f.keyText);
            bongoTapAge=0;
            bongoHoldTime=KeyboardHold;
            petCharge=0;
            path.pivoting=false;
            if(action!="bongoPaws")
            {
                pointerAnchor=pixels;
                Change("bongoPaws",.12);
                age=0;
            }
            bongo=true;
            adv=true;
        }
        if(bongo&&manual=="")
        {
            bongoTapAge+=dt;
            bongoHoldTime-=dt;
            if(bongoHoldTime<=0||moved||pointerMoved||eventNow||!f.bongoOnType)
            {
                path.LandAt(path.center,path.yaw,new V());
                if(moved||pointerMoved||eventNow)
                {
                    Change("idle",.18);
                }
                else
                {
                    rest=Math.Max(rest,f.fastRest?1.0:2.5);
                    standing=true;
                    Change("sit",.18);
                }
                bongo=false;
                adv=false;
            }
        }
        else if(bongo&&(bongoTapAge+=dt)>.145)
        {
            bongoSide=desk.Press(16+rng.Next(10)+14*rng.Next(2),null);
            bongoTapAge=0;
        }
        if(bongo)
        {
            double facing=Math.Sin(path.yaw)>=0?.24:-.24;
            path.yaw+=Ease.Delta(facing-path.yaw)*Ease.Follow(9,dt);
        }
        desk.Step(dt,bongo,f.keyHeld);
        // Organic Trigger B: High-speed >135-deg cursor reversal -> anime power Drift brake!
        if(allowPounce&&!f.fastRest&&driftCooldown<=0&&!playing&&!pouncing&&!petting&&!startling&&!adv&&
            !willHold&&action!="roll"&&action!="sleep"&&action!="wake"&&manual==""&&shakes.Count<2&&
            (action=="run"||path.curb>260)&&path.screenSpeed>360)
        {
            V petV=new V(path.ChaseVelocity.x,0,path.ChaseVelocity.z*Axes.Below);
            V curV=new V(path.velocity.x,0,path.velocity.z*Axes.Below);
            if(petV.Length>240&&curV.Length>360)
            {
                double dot=petV.Unit(V.Z).Dot(curV.Unit(V.Z));
                if(dot<-0.7071)
                {
                    driftSign=(petV.x*curV.z-petV.z*curV.x)>=0?1:-1;
                    driftSlideVel=path.ChaseVelocity*0.55;
                    driftPreview=false;
                    driftCooldown=3.2+rng.NextDouble()*1.4;
                    path.pivoting=false;
                    Change("drift",.06);
                    age=0;
                    drifting=true;
                    adv=true;
                }
            }
        }
        if(drifting&&!driftPreview)
        {
            double du=Ease.Limit(age/.72);
            if(du<.65)
            {
                double slide=1.0-du/.65;
                path.center+=driftSlideVel*(slide*dt);
                if(f.width>0&&f.height>0)
                {
                    double maxX=f.width/unit;
                    double maxZ=f.height/(unit*Axes.Below);
                    double padX=Math.Min(28.0,maxX*0.25);
                    double padTop=Math.Min(56.0/Axes.Below,maxZ*0.25);
                    double padBot=Math.Min(18.0/Axes.Below,maxZ*0.25);
                    path.center.x=Ease.Bound(path.center.x,padX,Math.Max(padX,maxX-padX));
                    path.center.z=Ease.Bound(path.center.z,padTop,Math.Max(padTop,maxZ-padBot));
                }
            }
            if(du>.52)
            {
                V delta=point-path.center;
                if(delta.Squared>4)
                {
                    double goalYaw=Math.Atan2(delta.x,delta.z);
                    path.yaw+=Ease.Delta(goalYaw-path.yaw)*Ease.Follow(14,dt);
                }
            }
            if(age>=.72)
            {
                double rem=Pursuit.Visible(point-path.center);
                double keepRunDist=(!f.fastRest&&clearance)?(path.RestRadius+38.0):80.0;
                bool keepRunning=rem>keepRunDist;
                V exitVel=Pursuit.Forward(path.yaw)*(keepRunning?Math.Min(420,rem*1.8):25);
                path.LandAt(path.center,path.yaw,exitVel);
                drifting=false;
                adv=false;
                if(keepRunning)
                {
                    gaitMix=.75;
                    Change("run",.10);
                }
                else
                {
                    gaitMix=0;
                    Change("idle",.14);
                }
            }
        }
        double effDpi=f.dpi>0?f.dpi:1.0;
        bool cursorMovedSinceTap=!double.IsNaN(tapCursorAnchor.x)&&(pixels-tapCursorAnchor).Length>6.0*effDpi;
        bool canStepBack=stepAside||clearance;
        bool interruptBack=f.press!=0||f.grab||f.leftHeld||f.scroll!=0||f.typed||f.volume!=0||
            !string.IsNullOrEmpty(f.demo)||cursorMovedSinceTap||!canStepBack;
        if(steppingBack&&(interruptBack||playing||pouncing||petting||startling||adv||action=="roll"))
        {
            steppingBack=false;
            path.LandAt(path.center,path.yaw,path.travel*.35);
        }
        if(playing||pouncing||petting||startling||adv||willHold||action=="roll")
        {
            ClearTapState();
            if(playing)calling=-1;
        }
        else Tap(f.press,tapTargetPlane,pixels,point,dt,f.width,f.height,unit,true,canStepBack,cursorMovedSinceTap);
        heldTime=willHold?heldTime+dt:0;
        hold=Ease.Bound(hold+(willHold?dt/.24:-dt/.2),0,1);
        ball=willHold;
        if(moved||eventNow||(manual!=""&&!idleQuirkPlaying)||calling>=0||playing||pouncing||petting||startling||
            (adv&&!idleQuirkPlaying)||action=="roll"||action=="wake"||ball||f.demo!=null&&f.demo!="")
        {
            if(moved||eventNow||playing||pouncing||petting||startling||(adv&&!idleQuirkPlaying)||action=="roll"||action=="wake"||ball)
            {
                rest=0;standing=false;idleQuirkTried=false;idleQuirkAt=0;
            }
            else if(!idleQuirkPlaying)
            {
                rest=0;standing=false;
            }
        }
        else if(!Travelling&&!idleQuirkPlaying&&paw==0&&!tapStepping&&!tapAtTarget&&!steppingBack&&!(inDeadzone&&path.screenSpeed>15))rest+=dt;
        // Subtle natural energy rhythm: sprinting/pouncing tires slightly; resting/petting recovers
        if(action=="run")energy=Math.Max(.25,energy-dt*.055);
        else if(pouncing)energy=Math.Max(.25,energy-dt*.22);
        else if(action=="sleep"||action=="lieDown"||action=="sit"||petting)energy=Math.Min(1,energy+dt*.085);
        else energy=Math.Min(1,energy+dt*.02);
        if(rest>.5&&!standing && !path.pivoting)
        {
            standing=true;
            double goal=path.RestDirection(0,f.width/unit,0,f.height/unit/Axes.Below);
            if(Math.Abs(Ease.Delta(path.yaw-goal))>.04)path.Pivot(goal,95/Pursuit.Radius);
        }
        if(action=="spinFall")
        {
            double target=clockwise?Math.PI/4:-Math.PI/4;
            if(age>.37&&age<1.48)
                path.yaw+=Ease.Delta(target-path.yaw)*Math.Min(1,dt/Math.Max(dt,1.44-age));
        }
        // Tier 3 (Run-up + optional Pounce): When the cursor is very far away, first sprint
        // to close into striking range, then probabilistically (energy-influenced ~35-65%)
        // pause-crouch and pounce right onto the cursor.
        if(!f.fastRest&&!playing&&!pouncing&&!petting&&!startling&&!adv&&!willHold&&!tapStepping&&!tapAtTarget&&!steppingBack&&paw==0&&
            !f.leftHeld&&!f.pointerText&&!f.pointerPrecise&&action!="roll"&&action!="sleep"&&action!="wake"&&
            manual==""&&shakes.Count<2)
        {
            bool preyToy=activeToy==CursorToys.Laser||activeToy==CursorToys.Mouse||activeToy==CursorToys.Sword;
            bool playToy=activeToy==CursorToys.Yarn||activeToy==CursorToys.Feather||activeToy==CursorToys.Book||activeToy==CursorToys.Signature;
            double pounceGap=preyToy?375:playToy?410:440;
            if(!clearance&&!stepAside&&visibleGap>145&&!approachActive&&action!="run")
                path.RestRadius=35+rng.NextDouble()*19;
            if(allowPounce)
            {
                if(visibleGap>pounceGap&&!approachActive&&pounceCooldown<=0)
                {
                    approachActive=true;
                    runApproachTime=0;
                    double boost=preyToy?.20:playToy?.10:0;
                    approachWillPounce=rng.NextDouble()<Math.Min(.88,.35+.30*energy+boost);
                }
                if(approachActive)
                {
                    if(visibleGap<165)
                    {
                        approachActive=false;
                        runApproachTime=0;
                    }
                    else
                    {
                        if(action=="run"||path.curb>180)runApproachTime+=dt;
                        // After a genuine running approach (0.22s+), once in sweet-spot leap range
                        // (205..405 units), plant paws, crouch briefly, and leap right onto the cursor!
                        if(approachWillPounce&&pounceCooldown<=0&&runApproachTime>=.22&&
                            visibleGap>=205&&visibleGap<=405)
                        {
                            approachActive=false;
                            runApproachTime=0;
                            StartPounce(point,false);
                            pouncing=true;
                        }
                    }
                }
            }
            else
            {
                approachActive=false;
                runApproachTime=0;
            }
        }
        else
        {
            approachActive=false;
            runApproachTime=0;
        }
        if(f.fastRest)path.RestRadius=Pursuit.Radius;
        else if(stepAside)path.RestRadius=AsideRadius;
        else if(clearance)path.RestRadius=Pursuit.Radius*1.62;
        V pursuer=point;
        if(willHold)pursuer+=new V(0,0,7.5/Axes.Below);
        bool brake=shakes.Count>=2||action=="purr360";
        if(action=="purr360")pursuer=centerOfPlay;
        else if(brake)pursuer=Plane(shakes.Middle,unit);
        releaseTime=Math.Max(0,releaseTime-dt);
        bool holdStill=action=="spinFall"||action=="purr360"&&!f.fastRest||pouncing||petting||startling||adv||sitWatch||inDeadzone||demoLock>0||(!f.fastRest&&petCharge>.08)||action=="playToy"||action=="lieDown"||action=="sleep"||tapStepping||tapAtTarget||steppingBack;
        if(playing&&!f.fastRest)
        {
            // Skids to a halt, then spins on the spot however far the pointer goes.
            path.center+=spinSlideVel*dt;
            spinSlideVel*=Math.Exp(-12*dt);
        }
        path.Follow(pursuer,brake?new V():path.velocity,dt,holdStill,brake,releaseTime>0);
        if(tapStepping)
        {
            V prevC=path.center;
            double u=Ease.Limit(swatTime/0.37);
            path.center=V.Mix(tapFrom,tapTo,Ease.Smooth(u));
            double yawU=Ease.Smooth(Ease.Limit(u/0.72));
            path.yaw=Ease.Delta(tapStartYaw+Ease.Delta(tapFace-tapStartYaw)*yawU);
            if(u>=1.0)
            {
                tapStepping=false;
                tapAtTarget=true;
                path.LandAt(tapTo,tapFace,new V());
                gaitMix=0;
                if(action=="walk"||action=="run")Change("idle",.08);
            }
            else
            {
                UpdateManualTravel(prevC,dt,true);
            }
            return;
        }
        if(tapAtTarget)
        {
            path.center=tapTo;
            path.yaw=tapFace;
            path.travel=new V();
            path.speed=Ease.Mix(path.speed,0,Ease.Follow(22,dt));
            path.curb=path.speed;
            return;
        }
        if(steppingBack)
        {
            V prevC=path.center;
            backClock+=dt;
            double u=Ease.Limit(backClock/Math.Max(0.05,backDur));
            path.center=V.Mix(backFrom,backTo,Ease.Smooth(u));
            V lookCursor=Plane(pixels,unit)-path.center;
            double wantYaw=ClampTapFace(lookCursor,path.yaw);
            path.yaw=Ease.Delta(path.yaw+Ease.Delta(wantYaw-path.yaw)*Ease.Follow(12,dt));
            if(u>=1.0)
            {
                steppingBack=false;
                path.LandAt(backTo,path.yaw,new V());
                restAnchor=point;
                gaitMix=0;
                Change("idle",.16);
            }
            else
            {
                UpdateManualTravel(prevC,dt,false);
            }
            return;
        }
        if(playing||pouncing||petting||startling||adv||action=="roll"||manual!=""&&manual!="stretch")return;
        if(action=="wake"&&age<(fastWake?.29:2.8)&&manual==""&&!eventNow)return;
        if(Travelling&&pause<=0)
        {
            TrackGait(dt);
            return;
        }
        quickRest=f.fastRest;
        bool canSleep=quickRest||f.allowSleep;
        bool hasIdleToy=allowQuirks&&!quickRest&&f.idleToyMode!=IdleToys.None;
        double sitAt=quickRest?1.0:2.5;
        double lieAt=quickRest?2.2:(hasIdleToy?38.0:9.0);
        double sleepAt=quickRest?3.71:(hasIdleToy?44.0:12.5);
        sleepAtCur=sleepAt;
        if(hasIdleToy&&calmTime>=playFrom&&action!="sleep"&&action!="lieDown"&&paw==0&&calling<0&&busyAge<=0&&!willHold)
        {
            if(calmTime<playFrom+playFor)
            {
                if(action!="playToy")
                {
                    activeIdleToy=IdleToys.PickReal(f.idleToyMode,rng);
                    idleToyClock=0;
                    Change("playToy",.22);
                }
                return;
            }
            else
            {
                playFrom=calmTime+8.0+rng.NextDouble()*6.0;
                playFor=14.0+rng.NextDouble()*6.0;
                if(action=="playToy") Change("sit",.25);
            }
        }
        else if(action=="playToy"&&manual=="")
        {
            Change("sit",.22);
        }
        // Spontaneous pre-sleep feline quirks (wash, knead, gentle curiosity tap, or rare easter eggs)
        // Only occasionally (global 20-30s cooldown, at most once per rest), keeping desktop life fresh!
        if(allowQuirks&&!quickRest&&action=="sit"&&!idleQuirkTried&&!path.pivoting&&idleQuirkCooldown<=0&&
            paw==0&&calling<0&&busyAge<=0&&!willHold)
        {
            if(idleQuirkAt<=0)idleQuirkAt=4.2+rng.NextDouble()*2.6;
            if(rest>=idleQuirkAt)
            {
                idleQuirkTried=true;
                if(rng.NextDouble()<.65)
                {
                    idleQuirkCooldown=20+rng.NextDouble()*10;
                    double roll=rng.NextDouble();
                    string qName=null;
                    double qDur=2.45, qBlend=.18;
                    if(energy>=.45)
                    {
                        if(roll<.12){qName="wash";qDur=2.45;qBlend=.20;}
                        else if(roll<.22){qName="knead";qDur=2.65;qBlend=.20;}
                        else if(roll<.32){qName="earScratch";qDur=2.35;qBlend=.18;}
                        else if(roll<.42){qName="peekBug";qDur=2.75;qBlend=.18;}
                        else if(roll<.51){qName="sneeze";qDur=1.75;qBlend=.10;}
                        else if(roll<.62){qName="bigYawn";qDur=2.90;qBlend=.18;}
                        else if(roll<.72){qName="chaseTail";qDur=2.50;qBlend=.10;}
                        else if(roll<.82){qName="stalk";qDur=2.40;qBlend=.16;}
                        else if(roll<.92){qName="bellyFlop";qDur=2.65;qBlend=.12;}
                    }
                    else
                    {
                        if(roll<.18){qName="bigYawn";qDur=2.90;qBlend=.18;}
                        else if(roll<.34){qName="wash";qDur=2.45;qBlend=.20;}
                        else if(roll<.46){qName="bellyFlop";qDur=2.65;qBlend=.12;}
                        else if(roll<.58){qName="knead";qDur=2.65;qBlend=.20;}
                        else if(roll<.70){qName="earScratch";qDur=2.35;qBlend=.18;}
                        else if(roll<.78){qName="sneeze";qDur=1.75;qBlend=.10;}
                        else if(roll<.86){qName="peekBug";qDur=2.75;qBlend=.18;}
                        else if(roll<.92){qName=null;}
                        else if(roll<.96){qName="stalk";qDur=2.40;qBlend=.16;}
                        else{qName="chaseTail";qDur=2.50;qBlend=.10;}
                    }
                    if(qName!=null)
                    {
                        manual=qName;duration=qDur;idleQuirkPlaying=true;
                        path.pivoting=false;
                        Change(qName,qBlend);age=0;
                        return;
                    }
                    else
                    {
                        // Playful curiosity poke at the idle cursor (left or right paw)
                        Tap(rng.Next(2)==0?1:2,tapTargetPlane,pixels,point,dt,f.width,f.height,unit,false,false,false);
                    }
                }
            }
        }
        if(busyAge>.22&&path.screenSpeed<25)Change("loading",.31);
        else if(canSleep&&rest>lieAt&&!path.pivoting)
        {
            if(action=="lieDown"&&age>=1.51&&rest>=sleepAt)Change("sleep",.22);
            else if(action!="sleep")Change("lieDown",.18);
        }
        else if(rest>=sitAt&&!path.pivoting)Change("sit",.34);
        else if(pause>0)pause-=dt;
        else TrackGait(dt);
    }

    // The moves turn anticlockwise as drawn; the pet spins the way the pointer was circled.
    Posture Spin(Posture p){return clockwise?p.Mirrored():p;}

    Posture BasePose(double dt)
    {
        switch(action)
        {
            case "walk": return Gait(dt,false);
            case "run": return Gait(dt,true);
            case "sit": return Moves.Sit(age,false);
            case "loading":
                if(manual=="loading"||rest>=1)return Moves.Sit(age,true);
                Posture lp=Moves.Idle(age);
                lp.spinner=1;
                return lp;
            case "lieDown":
            {
                double u=Ease.Limit((manual=="lieDown"?0:.2775)+age/2.1);
                Posture p=Moves.Settle(u);
                if(u>=1)
                {
                    // Gentle cozy breathing while lying awake before falling asleep
                    double breath=Math.Sin(age*2.2);
                    p.chest.y+=.45*breath;
                    p.head.y+=.25*breath;
                }
                if(manual!="lieDown")
                {
                    double sleepAt=quickRest?3.71:sleepAtCur;
                    p.snooze=quickRest?Ease.Ramp(u,.91,.99):Ease.Ramp(rest,sleepAt-1.0,sleepAt-.1);
                }
                return p;
            }
            case "sleep": return activeCoat==Characters.Snowball?Moves.SnowballSleep(age):Moves.Sleep(age);
            case "wake":
                return Moves.Wake(Ease.Limit(fastWake?age/.88:age/2.8));
            case "roll": return Moves.Roll(rollPhase);
            case "purr360": return Spin(Moves.Purr(Ease.Limit(age/2.6)));
            case "spinFall": return Spin(Moves.Stumble(Ease.Limit(age/3.6)));
            case "wash": return activeCoat==Characters.Snowball?Moves.SnowballCarrotChomp(Ease.Limit(age/2.45)):Moves.Wash(Ease.Limit(age/2.45));
            case "knead": return activeCoat==Characters.Snowball?Moves.SnowballBossThump(Ease.Limit(age/2.65)):Moves.Knead(Ease.Limit(age/2.65));
            case "pounce": return Moves.Pounce(Ease.Limit(age/Math.Max(.1,jumpDuration)),jumpHeight);
            case "earScratch": return Moves.EarScratch(Ease.Limit(age/2.35));
            case "peekBug": return activeCoat==Characters.Snowball?Moves.SnowballCarrotChomp(Ease.Limit(age/2.75)):Moves.PeekBug(Ease.Limit(age/2.75));
            case "pet": return activeCoat==Characters.Snowball?Moves.SnowballPet(petPhase,petLean):Moves.Pet(petPhase,petLean,petWasSitting);
            case "startle": return Moves.Startle(Ease.Limit(age/.58));
            case "playToy": return IdleToys.BuildPose(activeIdleToy,idleToyClock);
            case "backflip": return Moves.Backflip(Ease.Limit(age/1.15));
            case "drift": return Moves.Drift(Ease.Limit(age/.72),driftSign);
            case "stalk": return Moves.Stalk(Ease.Limit(age/2.40));
            case "chaseTail": return Moves.ChaseTail(Ease.Limit(age/2.50));
            case "waveHello": return Moves.WaveHello(Ease.Limit(age/2.10));
            case "sneeze": return Moves.Sneeze(Ease.Limit(age/1.75));
            case "bigYawn": return Moves.BigYawn(Ease.Limit(age/2.90));
            case "bellyFlop": return Moves.BellyFlop(Ease.Limit(age/2.65));
            case "victoryDance": return Moves.VictoryDance(Ease.Limit(age/2.50));
            case "edgePeek": return Moves.EdgePeek(Ease.Limit(age/2.40));
            case "bongoPaws":
            {
                Posture tp=Moves.BongoPaws(bongoTapAge,bongoSide);
                tp.slapL=tp.slapR=0;
                return tp;
            }
            case "heroHover": return Moves.HeroHover(Ease.Limit(age/2.50),activeCoat);
            default: return Moves.Idle(age);
        }
    }

    void Enliven(ref Posture p,double dt)
    {
        bool busy=action=="spinFall"||action=="roll"||action=="sleep"||action=="wake"||
            action=="backflip"||action=="bellyFlop"||action=="chaseTail"||action=="sneeze"||action=="bigYawn";
        // Second-order ear spring driven by acceleration, turns and paw impacts.
        double accel=(path.speed-prevSpeed)/Math.Max(.008,dt);
        prevSpeed=path.speed;
        double impulse=Ease.Bound(accel*.00045,-.28,.28)+(hit!=0?.26:0);
        int steps=Math.Max(1,(int)Math.Ceiling(dt/.012));
        double h=dt/steps;
        for(int i=0;i<steps;i++)
        {
            earVel+=((-earSpring)*260-earVel*16+impulse*42)*h;
            earSpring=Ease.Bound(earSpring+earVel*h,-.35,.35);
            impulse=0;
        }
        // Organic irregular blinking + affectionate slow-blink ("cat I-love-you") when calm
        if(quickRest)
        {
            blink+=dt;
            if(blink>4.4)blink-=4.4;
            if(!busy && p.open>.6 && p.happy<.3 && p.dizzy<.1)
            {
                double dip=Ease.Window(blink,3.82,3.90,3.95,4.06);
                p.open=Math.Min(p.open,1-.95*dip);
            }
        }
        else
        {
            blinkTimer+=dt;
            if(blinkTimer>=nextBlink+blinkDur)
            {
                blinkTimer=0;
                nextBlink=2.1+rng.NextDouble()*4.3;
                double r=rng.NextDouble();
                if((action=="idle"||action=="sit")&&r<.14)
                {
                    blinkKind=2;blinkDur=.72; // Affectionate slow-blink
                }
                else if(r<.28)
                {
                    blinkKind=1;blinkDur=.36; // Playful double-blink
                }
                else
                {
                    blinkKind=0;blinkDur=.18; // Normal blink
                }
            }
            if(!busy && action!="pet" && action!="startle" && p.open>.6 && p.happy<.3 && p.dizzy<.1 && blinkTimer>=nextBlink)
            {
                double bu=Ease.Limit((blinkTimer-nextBlink)/Math.Max(.08,blinkDur));
                double dip=blinkKind==1
                    ? Math.Max(Ease.Pulse(bu,.24,.20),Ease.Pulse(bu,.76,.20))
                    : blinkKind==2
                        ? Ease.Window(bu,0,.35,.62,1)
                        : Ease.Pulse(bu,.45,.45);
                p.open=Math.Min(p.open,1-.95*dip);
                if(blinkKind==2)p.happy=Math.Max(p.happy,.38*dip);
            }
        }
        // Independent organic ear flicks (listening to ambient sounds)
        earTwitchTimer+=dt;
        double twitchL=0,twitchR=0;
        if(earTwitchTimer>=earTwitchNext+.26)
        {
            earTwitchTimer=0;
            earTwitchNext=quickRest?4.5:(3.2+rng.NextDouble()*5.5);
            earTwitchSide=quickRest?1:(rng.Next(2)==0?1:-1);
        }
        if(earTwitchTimer>=earTwitchNext)
        {
            double tu=Ease.Limit((earTwitchTimer-earTwitchNext)/.26);
            double flick=Ease.Pulse(tu,.42,.42);
            if(earTwitchSide>0)twitchL=flick; else twitchR=flick;
        }
        // Dynamic hunter pupil dilation: expands into glossy boba orbs when pouncing/swatting/hunting,
        // subtly relaxes into vertical almond when peacefully sitting or drowsy.
        // Toy synergy: Laser/Mouse triggers peak hunter alertness; Fish triggers bright foodie sparkle;
        // Yarn/Feather triggers playful wide-eyed curiosity.
        bool preyToy=activeToy==CursorToys.Laser||activeToy==CursorToys.Mouse||activeToy==CursorToys.Sword;
        bool fishToy=activeToy==CursorToys.Fish||activeToy==CursorToys.Peach||activeToy==CursorToys.Carrot||activeToy==CursorToys.Signature;
        bool playToy=activeToy==CursorToys.Yarn||activeToy==CursorToys.Feather||activeToy==CursorToys.Book;
        double pace=Ease.Ramp(path.screenSpeed,15,240);
        double excited=Ease.Limit(pace*.45+(paw!=0?.85:0)+(calling>=0?.7:0)+(hold>0?.75:0)+
            (action=="purr360"?.95:0)+(action=="knead"?.78:0)+(action=="wash"?.62:0)+
            (action=="pounce"?1:0)+(action=="peekBug"?.95:0)+(action=="startle"?1:0)+
            (preyToy?.26:playToy?.16:fishToy?.22:0));
        double wantPupil=(action=="pounce"||action=="startle"||action=="peekBug"||paw!=0)?.95
            :(action=="run"||hold>0)?.65
            :(action=="sit"&&rest>3.5||action=="lieDown")?(preyToy?0:-.35)
            :(pace*.55-.12+(preyToy?.36:playToy?.22:fishToy?.18:0));
        wantPupil=Ease.Bound(wantPupil,-.45,1.0);
        pupilSmooth=Ease.Mix(pupilSmooth,wantPupil,Ease.Follow(wantPupil>pupilSmooth?11:4.2,dt));
        if(p.pupil==0)p.pupil=pupilSmooth;
        else p.pupil=Math.Max(p.pupil,pupilSmooth);

        if(!busy&&action!="pet")
        {
            double sway=Math.Sin(step*2.1);
            double turnEar=Ease.Bound(path.turnRate*.022,-.12,.12);
            double toyEar=preyToy?.07:playToy?.04:0;
            p.earL+=.04*Math.Sin(step*3.4)+.14*twitchL+earSpring+turnEar;
            p.earR+=.04*Math.Sin(step*3.4+.9)+.14*twitchR+earSpring-turnEar;
            p.spreadL+=.09*twitchL+.05*excited+Math.Abs(earSpring)*.45+toyEar;
            p.spreadR+=.09*twitchR+.05*excited+Math.Abs(earSpring)*.45+toyEar;
            if(action=="idle"||action=="sit")
            {
                double tilt=Ease.Bound(look*.28,-.20,.20)+.05*sway;
                p.look.z+=tilt;
            }
            p.tiltTip+=.26*Math.Sin(step*3.1)+.35*excited*Math.Sin(step*5.8)+(fishToy?.22*Math.Sin(step*4.6):0);
            p.spark=Ease.Limit(p.spark+excited*.85+.25*Ease.Ramp(path.speed,12,180)+(fishToy?.24:0));
            p.smile=Ease.Limit(p.smile+.45+.45*excited+(action=="sit"?.28:0)+(fishToy?.22:0));
            p.blush=Ease.Limit(p.blush+.20+.62*excited+(p.happy>.4?.35:0)+(fishToy?.18:0));
        }
        else if(action=="sleep")
        {
            p.blush=Math.Max(p.blush,.34);
            p.smile=Math.Max(p.smile,.38);
            if(sleepPeek>.02)
            {
                double pk=Math.Sin(Math.PI*sleepPeek);
                p.open=Math.Max(p.open,.28*pk);
                p.earL+=.22*pk;
                p.spreadL+=.18*pk;
            }
        }
        if(activeCoat==Characters.Snowball)
        {
            // Authentic Illumination Snowball micro-behaviors:
            // 1) Rapid bunny nose twitch every ~1.4-2.4s!
            snowNoseClock+=dt;
            if(snowNoseClock>=snowNoseNext+.32)
            {
                snowNoseClock=0;
                snowNoseNext=quickRest?1.8:(1.3+rng.NextDouble()*1.4);
            }
            if(snowNoseClock>=snowNoseNext && p.snowNose==0)
            {
                double nu=(snowNoseClock-snowNoseNext)/.32;
                p.snowNose=Math.Sin(nu*Ease.Tau*2.0)*Math.Sin(nu*Math.PI);
            }
            // 2) Iconic Sewer-Scene "Cute <-> Boss Rant <-> Instant Angelic Switch" whiplash while idling/sitting!
            if((action=="idle"||action=="sit")&&paw==0&&calling<0&&!busy)
            {
                snowPsychoClock+=dt;
                if(snowPsychoClock>=snowPsychoNext+snowPsychoDur)
                {
                    snowPsychoClock=0;
                    snowPsychoNext=quickRest?5.0:(5.0+rng.NextDouble()*4.0);
                    snowMoodVariant=(snowMoodVariant+1)%3;
                    snowPsychoDur=snowMoodVariant==0?2.6:(1.9+rng.NextDouble()*0.7);
                }
                if(snowPsychoClock>=snowPsychoNext)
                {
                    double pu=Ease.Limit((snowPsychoClock-snowPsychoNext)/Math.Max(.2,snowPsychoDur));
                    if(snowMoodVariant==0)
                    {
                        // Full iconic whiplash: sharp Boss Glare -> Squeeze-Scream -> split-second angelic "Follow me!" grin!
                        double glare=Ease.Window(pu,0,.06,.34,.40);
                        double sqz=Ease.Window(pu,.36,.42,.60,.65);
                        double angel=Ease.Window(pu,.65,.70,.93,1.0);
                        p.snowPsycho=Math.Max(p.snowPsycho,glare);
                        p.snowSqueeze=Math.Max(p.snowSqueeze,sqz);
                        p.snowManic=Math.Max(p.snowManic,angel);
                        p.snowAngerFx=Math.Max(p.snowAngerFx,glare*.7+sqz);
                        p.snowSparkle=Math.Max(p.snowSparkle,angel);
                        p.mouth=Math.Max(p.mouth,Math.Max(.72*glare,Math.Max(.88*sqz,.80*angel)));
                        double vib=Math.Sin(step*30.0)*(glare*.45+sqz*.95);
                        p.head.x+=.65*vib;
                        p.earL+=.18*glare+.30*sqz;
                        p.earR+=.28*glare+.38*sqz;
                        double thump=Math.Max(0,Math.Sin(pu*Ease.Tau*5.0))*Ease.Window(pu,.34,.40,.60,.64);
                        p.br.y=Math.Max(p.br.y,8.5*thump);
                        p.snowDust=Math.Max(p.snowDust,thump*.75);
                    }
                    else if(snowMoodVariant==1)
                    {
                        // Heavy-lidded sarcastic eye-roll (00:20.8: "The leader makes up the password, idiots!")
                        double hv=Ease.Window(pu,0,.08,.86,1.0);
                        p.snowHeavyLids=Math.Max(p.snowHeavyLids,hv);
                        p.mouth=Math.Max(p.mouth,.46*hv*(.5+.5*Math.Sin(step*11.0)));
                        p.look.z+=.10*hv;
                    }
                    else
                    {
                        // Quick suspicious side-eye glare + impatient hind-foot thump -> snap back to innocent!
                        double whiplash=Ease.Window(pu,0,.05,.90,1.0);
                        p.snowPsycho=Math.Max(p.snowPsycho,whiplash);
                        p.snowAngerFx=Math.Max(p.snowAngerFx,.65*whiplash);
                        p.mouth=Math.Max(p.mouth,.68*whiplash);
                        double vib=Math.Sin(step*30.0)*whiplash;
                        p.head.x+=.55*vib;
                        p.earL+=.14*whiplash;
                        p.earR+=.26*whiplash;
                        double thump=Math.Max(0,Math.Sin(pu*Ease.Tau*4.0))*Ease.Window(pu,.22,.30,.72,.82);
                        p.br.y=Math.Max(p.br.y,9.0*thump);
                        p.snowDust=Math.Max(p.snowDust,thump*.8);
                    }
                }
            }
            else if(action=="pounce"||action=="startle")
            {
                p.snowPsycho=Math.Max(p.snowPsycho,1.0);
                p.snowAngerFx=Math.Max(p.snowAngerFx,0.85);
                p.earL+=.42; p.earR+=.48;
            }
            // When Snowball shouts/calls, brandish his 3D Orange Carrot Key with joyful grin + sparkle!
            if(calling>=0)
            {
                double ct=Ease.Limit(calling/1.1);
                double cw=Ease.Window(ct,.04,.16,.80,.96);
                p.snowCarrot=Math.Max(p.snowCarrot,cw);
                p.snowManic=Math.Max(p.snowManic,cw);
                p.snowSparkle=Math.Max(p.snowSparkle,cw*.85);
                p.fl=V.Mix(p.fl,new V(14.0,26.0,14.0),cw);
            }
            // Snowball never gets anime pink blush
            p.blush=0;
        }
        else if(activeCoat==Characters.Max)
        {
            // Max: anxious worried inner-brow raise when cursor moves far away; joyful rapid tail wag when close or petted!
            double cursorGap=Pursuit.Visible(path.cursor-path.center);
            double worry=Ease.Ramp(cursorGap,130,310)*(action=="pet"?0:1);
            p.slopExpr=Math.Max(p.slopExpr,worry);
            bool happyNear=action=="pet"||cursorGap<115||calling>=0;
            if(happyNear&&!busy)
            {
                double wagAmp=action=="pet"?0.72:0.42;
                double wagFreq=action=="pet"?11.5:7.8;
                p.tailSide+=wagAmp*Math.Sin(step*wagFreq);
                p.hook+=0.55*wagAmp*Math.Cos(step*wagFreq);
                p.tiltTip+=0.45*Math.Sin(step*wagFreq);
                p.slopPant=Math.Max(p.slopPant,action=="pet"?0.75:0.25);
            }
            p.blush=0;
        }
        else if(activeCoat==Characters.Duke)
        {
            // Duke: big dopey warm toothy grin + lumbering joyful shaggy tail wag & tongue-pant when excited/running/petted!
            double dukeJoy=Ease.Limit((action=="run"?.85:action=="pet"?.95:action=="walk"?.45:0)+(calling>=0?.8:0));
            p.slopPant=Math.Max(p.slopPant,dukeJoy*(0.65+0.35*Math.Sin(step*9.0)));
            if(!busy)
            {
                p.tailSide+=0.34*Math.Sin(step*5.2)*(0.45+0.55*dukeJoy);
                p.scale*=1+0.012*dukeJoy*Math.Sin(step*9.0);
            }
            p.blush=0;
        }
        else if(activeCoat==Characters.Gidget)
        {
            // Gidget: excited fluffy cloud-bounce when moving, fierce protective glare when pouncing/swatting, lovestruck hearts when petted!
            if(action=="pounce"||action=="startle")
            {
                p.slopExpr=Math.Max(p.slopExpr,1.0);
                p.earL+=.28; p.earR+=.28;
            }
            else if(action=="pet")
            {
                p.hearts=Math.Max(p.hearts,1.0);
                p.blush=Math.Max(p.blush,0.95);
                p.spark=1.0;
                p.offset.y+=1.8*Math.Abs(Math.Sin(step*6.2));
            }
            else if((action=="walk"||action=="run")&&!busy)
            {
                // Bouncy fluffy Pomeranian cloud hop!
                double bAmp=action=="run"?3.2:1.5;
                p.offset.y+=bAmp*Math.Abs(Math.Sin(step*9.2));
                p.scale*=1+0.025*Math.Sin(step*9.2);
            }
        }
        else if(activeCoat==Characters.Chloe)
        {
            // Chloe: extra slow, lazy, unbothered deadpan lids ("meh" energy!) & minimal tail flick
            p.slopExpr=Math.Max(p.slopExpr,action=="pet"?0.30:0.85);
            if(!busy&&action!="pet")
            {
                p.spark*=0.25;
                p.smile*=0.20;
                p.blush=0;
                // Heavy slow sleepy blinks
                p.open=Math.Min(p.open,0.78);
            }
        }
        else if(activeCoat==Characters.Mel)
        {
            // Mel: hyperactive goofy tongue-panting & rapid excited Pug ear + donut-tail bounce!
            if(!busy)
            {
                double hype=Ease.Limit(0.45+excited*0.65+(action=="run"?.45:0)+(action=="pet"?.35:0));
                double pant=0.5+0.5*Math.Sin(step*13.5);
                p.slopPant=Math.Max(p.slopPant,hype*(0.55+0.45*pant));
                p.earL+=0.08*hype*Math.Sin(step*11.0);
                p.earR+=0.08*hype*Math.Sin(step*11.0+1.1);
                p.scale*=1+0.018*hype*Math.Sin(step*13.5);
                p.tailRise+=0.14*hype*Math.Sin(step*12.0);
            }
            p.blush=0;
        }
        else if(activeCoat==Characters.Buddy)
        {
            // Buddy: chill low-slung relaxed Dachshund cruise + satisfied back-scratch/stretch bliss ("AAAH~")!
            if(action=="pet"||hold>0.1)
            {
                double bliss=Math.Max(action=="pet"?1.0:0.0,hold);
                p.slopExpr=Math.Max(p.slopExpr,0.90*bliss);
                p.happy=Math.Max(p.happy,0.88*bliss);
                p.hips.y+=2.2*bliss*Math.Sin(step*3.4);
                p.chest.y-=1.4*bliss;
            }
            else if(!busy)
            {
                // Cool sarcastic low-energy eyes — never over-excited
                p.slopExpr=Math.Max(p.slopExpr,0.72);
                p.spark*=0.35;
            }
            p.blush=0;
        }
        else if(activeCoat==Characters.Norman)
        {
            // Norman: cute frantic little rodent nose/whisker wiggle + lost-in-the-vents curious head tilts!
            if(!busy&&!IsAdvGesture(action))
            {
                double cycle=Ease.Fraction(step*0.62);
                double burst=Ease.Window(cycle,0.0,0.08,0.32,0.42);
                p.slopWiggle=Math.Sin(step*26.0)*burst;
                if(action=="idle"||action=="sit")
                {
                    // Curious "where is my apartment?" alternating head tilt!
                    double tiltWave=Math.Sin(step*1.35);
                    p.look.z+=0.18*tiltWave;
                    p.look.x+=0.12*Math.Sin(step*0.92);
                }
            }
            p.blush=0;
        }
        else if(activeCoat>=Characters.Chiikawa&&activeCoat<=Characters.Furuhonya)
        {
            // Distinct authentic Nagano Chiikawa micro-behaviors (strictly gated to IDs 8..15!)
            if(activeCoat==Characters.Chiikawa)
            {
                // Chiikawa: gentle shy bounce & happy cheering double-arm wiggle when excited/petted/calling ("WAH~!")
                double cheer=Ease.Limit((calling>=0?1.0:0.0)+(action=="pet"?.85:0.0)+(excited>.55?.65:0.0));
                if(!busy&&!IsAdvGesture(action))
                {
                    double shyBob=0.5+0.5*Math.Sin(step*3.6);
                    p.offset.y+=0.9*shyBob+2.2*cheer*Math.Abs(Math.Sin(step*10.5));
                    p.scale*=1+0.015*shyBob+0.025*cheer*Math.Sin(step*10.5);
                    if(cheer>0.25&&paw==0&&hold<0.05)
                    {
                        double wig=Math.Sin(step*15.5);
                        p.fl=V.Mix(p.fl,new V(22.5,24.5+5.5*wig,12.5),cheer);
                        p.fr=V.Mix(p.fr,new V(-22.5,24.5-5.5*wig,12.5),cheer);
                        p.blush=Math.Max(p.blush,.85*cheer);
                    }
                }
            }
            else if(activeCoat==Characters.Hachiware)
            {
                // Hachiware: bright cheerful cat-ear perk, playful blue tail swish & friendly wave when calling ("NYA~!")
                if(!busy&&!IsAdvGesture(action))
                {
                    p.tailSide+=0.34*Math.Sin(step*5.2);
                    p.hook+=0.26*Math.Cos(step*5.2);
                    if(calling>=0&&paw==0)
                    {
                        double wave=Math.Sin(step*13.0);
                        p.fl=V.Mix(p.fl,new V(23.5,25.5+4.5*wave,13.0),0.85);
                        p.spark=1.0;
                    }
                }
            }
            else if(activeCoat==Characters.Usagi)
            {
                // Usagi: iconic chaotic hyper-energy "YAHA!!" bouncy ear-wiggle & energetic hop!
                double yaha=Ease.Limit((calling>=0?1.0:0.0)+(action=="run"?.72:action=="walk"?.35:0.0)+(paw!=0?.65:0.0));
                if(!busy&&!IsAdvGesture(action))
                {
                    double hopOsc=Math.Abs(Math.Sin(step*(action=="run"?12.5:9.5)));
                    if(calling>=0||action=="walk"||action=="run")
                    {
                        p.offset.y+=(calling>=0?5.2:action=="run"?4.2:2.0)*hopOsc;
                        p.scale*=1+0.032*yaha*Math.Sin(step*11.0);
                    }
                    // Chaotic mischievous alternating tall-ear wiggle!
                    double eWig=Math.Sin(step*13.5);
                    p.earL+=0.14*(0.35+0.65*yaha)*eWig;
                    p.earR-=0.14*(0.35+0.65*yaha)*eWig;
                    p.spreadL+=0.12*yaha*Math.Abs(eWig);
                    p.spreadR+=0.12*yaha*Math.Abs(eWig);
                    if(calling>=0)
                    {
                        p.chibiYaha=Math.Max(p.chibiYaha,1.0);
                        p.fl=V.Mix(p.fl,new V(24.0,27.0+5.0*eWig,11.0),0.90);
                        p.fr=V.Mix(p.fr,new V(-24.0,27.0-5.0*eWig,11.0),0.90);
                    }
                }
            }
            else if(activeCoat==Characters.Momonga)
            {
                // Momonga: classic needy "Look at me!" rapid double-paw pleading bounce + extra starry sparkling eyes!
                double plead=Ease.Limit((calling>=0?1.0:0.0)+(action=="idle"||action=="sit"?(0.45+0.55*Ease.Window(Ease.Fraction(step*0.32),0.0,0.08,0.42,0.52)):0.35));
                p.chibiExpr=Math.Max(p.chibiExpr,plead);
                p.spark=Math.Max(p.spark,0.75+0.25*plead);
                if(!busy&&!IsAdvGesture(action))
                {
                    double pBounce=Math.Abs(Math.Sin(step*13.0))*plead;
                    p.offset.y+=2.4*pBounce;
                    p.tailSide+=0.26*Math.Sin(step*6.2);
                    if((calling>=0||plead>0.65)&&paw==0&&hold<0.05)
                    {
                        double pawTap=Math.Sin(step*18.0);
                        double wP=calling>=0?0.92:0.75;
                        p.fl=V.Mix(p.fl,new V(19.5,23.5+6.0*pawTap,16.0),wP);
                        p.fr=V.Mix(p.fr,new V(-19.5,23.5-6.0*pawTap,16.0),wP);
                    }
                }
            }
            else if(activeCoat==Characters.Rakko)
            {
                // Rakko: dignified proud warrior posture — steady, composed, focused!
                if(!busy)
                {
                    p.look.z*=0.35;
                    p.blush*=0.55;
                    p.scale=Ease.Mix(p.scale,1.0,0.45);
                }
            }
            else if(activeCoat==Characters.Kurimanju)
            {
                // Kurimanju: chill unhurried demeanor + iconic blissed-out "HAAA~!" eyes-closed happy gourmet sigh!
                if(!busy)
                {
                    p.look.z*=0.45;
                    double restSigh=(action=="sit"&&rest>3.2)?Ease.Window(Ease.Fraction(step*0.24),0.0,0.12,0.46,0.60):0.0;
                    double sigh=Ease.Limit((calling>=0?1.0:0.0)+restSigh*0.85+(action=="pet"?0.95:0.0));
                    p.chibiSigh=Math.Max(p.chibiSigh,sigh);
                    if(sigh>0.25)
                    {
                        p.happy=Math.Max(p.happy,0.92*sigh);
                        p.blush=Math.Max(p.blush,0.85*sigh);
                        p.scale*=1+0.028*sigh;
                    }
                }
            }
            else if(activeCoat==Characters.Shisa)
            {
                // Shisa: diligent enthusiastic bouncy energy + cheerful guardian-lion ear perk!
                if(!busy)
                {
                    double pep=Ease.Limit((calling>=0?1.0:0.0)+(action=="walk"||action=="run"?0.65:0.25));
                    p.offset.y+=1.6*pep*Math.Abs(Math.Sin(step*8.8));
                    p.earL-=0.06*pep; p.earR-=0.06*pep;
                    p.spark=Math.Max(p.spark,0.65*pep);
                }
            }
            else if(activeCoat==Characters.Furuhonya)
            {
                // Furuhonya / Kani-chan: sweet gentle shy happy smile + polite tiny double-paw cheer when calling/petted!
                if(!busy&&(calling>=0||action=="pet"))
                {
                    double joy=calling>=0?0.95:0.90;
                    p.happy=Math.Max(p.happy,joy);
                    p.blush=Math.Max(p.blush,0.82*joy);
                    if(calling>=0&&paw==0)
                    {
                        double bob=Math.Sin(step*11.0);
                        p.fl=V.Mix(p.fl,new V(21.0,22.0+3.5*bob,13.5),0.80);
                        p.fr=V.Mix(p.fr,new V(-21.0,22.0-3.5*bob,13.5),0.80);
                    }
                }
            }
        }
        else if(Characters.IsHero(activeCoat))
        {
            // Heroic micro-behaviors across all 12 Superheroes (IDs 24..29 & 36..41):
            // Energetic power-flare during swat/pounce/call + calm stillness when sleeping/settled!
            if(!busy)
            {
                bool resting=action=="sleep"||action=="lieDown";
                bool heroAction=paw!=0||action=="pounce"||calling>=0;
                if(resting)
                {
                    p.spark*=0.15;
                }
                else if(heroAction)
                {
                    p.spark=1.0;
                    p.earL-=.08; p.earR-=.08;
                    p.scale*=1.022;
                }
                else
                {
                    p.spark=Math.Max(p.spark,0.45+0.15*Math.Sin(step*3.2));
                }
            }
        }
    }

    public void Step(FrameInput f)
    {
        activeCoat=f.coat;
        double dt=Ease.Bound(f.dt,.001,.06);
        double unit=f.unit>0?f.unit:1;
        V pixels=new V(f.x,0,f.y);
        // Typing shakes the desk: a mouse that only trembles has not been used, so the pet stays at its keyboard.
        if(action=="bongoPaws"&&!f.reset&&(pixels-pointerAnchor).Length<=PointerSlack*(f.dpi>0?f.dpi:1))pixels=pointerAnchor;
        V aside=Plane(new V(f.asideX,0,f.asideY),unit);
        V point=Plane(pixels,unit)+aside;
        V tapTargetPlane=Plane(f.hasTapPoint?new V(f.tapX,0,f.tapY):pixels,unit);
        watch=new V()-aside;
        if(!initialized||f.reset)
        {
            Reset(point,pixels,f.time);
            if(!f.fastRest&&f.safeClickClearance)
            {
                path.RestRadius=Pursuit.Radius*1.62;
                path.center=point-Pursuit.Forward(path.yaw)*path.RestRadius;
            }
            prevUnit=unit;
            dt=.016;
        }
        else if(prevUnit>0 && Math.Abs(unit-prevUnit)>1e-6)
        {
            double kScale=prevUnit/unit;
            path.Rescale(kScale);
            feet.Rescale(kScale);
            restAnchor*=kScale;
            centerOfPlay*=kScale;
            jumpFrom*=kScale;
            jumpTo*=kScale;
            jumpSlideVel*=kScale;
            driftSlideVel*=kScale;
            activeTapGoal*=kScale;
            pendingTapGoal*=kScale;
            afterNextTapGoal*=kScale;
            tapFrom*=kScale;
            tapTo*=kScale;
            tapReturn*=kScale;
            backFrom*=kScale;
            backTo*=kScale;
            prevUnit=unit;
        }
        step+=dt;
        activeToy=(!f.fastRest&&f.toyReaction)?f.toy:CursorToys.Default;
        path.Observe(point,f.time);
        bool anyActivity=f.press!=0||f.scroll!=0||f.grab||f.volume!=0||f.typed||path.screenSpeed>6.0;
        if(anyActivity)
        {
            if(calmTime>0){playFrom=11.0+rng.NextDouble()*3.0;playFor=14.0+rng.NextDouble()*6.0;}
            calmTime=0;
        }
        else calmTime+=dt;
        Direct(ref f,pixels,point,tapTargetPlane,dt);
        age+=dt;
        if(action=="playToy") idleToyClock+=dt;
        idleToyFade+=((action=="playToy"?1.0:0.0)-idleToyFade)*Ease.Follow(8.5,dt);
        if(idleToyFade<0.01) idleToyFade=0;
        if(path.screenSpeed<12)stillTime+=dt; else stillTime=0;
        double wantWind=(action=="heroHover")?1.42:(action=="drift"||action=="backflip")?1.15:(action=="run"||action=="pounce")?1.0:(action=="walk"||ball)?0.45:(action=="spinFall")?0.72:0.0;
        if(Characters.IsHero(activeCoat))
        {
            // Smoothly damp cape/wing breeze during sleep/lieDown/settle (windSmooth follows exponentially -> zero 1-frame snap!)
            double heroBreeze;
            if(action=="sleep"||action=="lieDown") heroBreeze=0.04;
            else if(action=="settle") heroBreeze=0.14;
            else if(paw!=0||action=="pounce"||action=="heroHover"||action=="backflip"||action=="drift"||calling>=0) heroBreeze=1.28;
            else if(action=="run") heroBreeze=1.22;
            else heroBreeze=0.42+0.07*Math.Sin(step*2.6);
            if(wantWind<heroBreeze) wantWind=heroBreeze;
        }
        windSmooth+=((wantWind)-windSmooth)*Ease.Follow(7.0,dt);

        Posture target=BasePose(dt);
        double t=blend>0?Ease.Smooth(age/blend):1;
        body=t<1?Posture.Mix(previous,target,t):target;

        Posture p=body;
        if(action=="wake")p.snooze*=Ease.Ramp(age,.10,0);
        bool advAct=IsAdvGesture(action);
        bool clipped=action=="roll"||action=="purr360"||action=="spinFall"||action=="pounce"||
            action=="sleep"||action=="lieDown"||action=="wake"||action=="wash"||action=="knead"||
            action=="earScratch"||action=="peekBug"||action=="pet"||action=="startle"||action=="playToy"||advAct;
        double swayWeight=clipped?0:(action=="sit"||action=="loading")?.18:1;
        path.Sway(ref p,dt,swayWeight);

        bool softAim=action=="waveHello"||action=="edgePeek"||action=="bongoPaws";
        double aimWeight=softAim?.30:(clipped||action=="loading"?0:action=="sit"?.85:1);
        if(paw!=0)aimWeight=Math.Max(aimWeight,1);
        Aim(ref p,dt,aimWeight);

        if(paw!=0)
            Strike(ref p,hasActiveTapGoal?activeTapGoal:tapTargetPlane,Ease.Ramp(path.speed,25,160));
        if(calling>=0)
            Moves.Call(ref p,calling,volume);
        if(hold>0)
            Moves.Carry(ref p,heldTime,Ease.Smooth(hold));

        double preOffY=p.offset.y,preScale=p.scale;
        Enliven(ref p,dt);
        if(paw!=0)
        {
            double strikeLock=Ease.Window(swatTime,.14,.38,.56,.84);
            if(strikeLock>0)
            {
                p.offset.y=Ease.Mix(p.offset.y,preOffY,strikeLock);
                p.scale=Ease.Mix(p.scale,preScale,strikeLock);
            }
        }

        bool canSocial=(action=="idle"||action=="sit")&&!f.busy&&paw==0&&calling<0&&hold<=.01&&manual==""&&!tapStepping&&!tapAtTarget&&!steppingBack;
        if(canSocial&&(f.socialTurn!=0||f.socialTilt!=0||f.socialSmile!=0||f.socialEar!=0))
        {
            double sTurn=Ease.Bound(f.socialTurn,-.65,.65);
            double sTilt=Ease.Bound(f.socialTilt,-.35,.35);
            double sSmile=Ease.Bound(f.socialSmile,0,1);
            double sEar=Ease.Bound(f.socialEar,-.35,.45);
            p.look.x+=sTurn;
            p.look.z+=sTilt;
            p.gazeX=Ease.Bound(p.gazeX+sTurn*.65,-1,1);
            if(sSmile>0)
            {
                p.smile=Ease.Limit(p.smile+sSmile*.55);
                p.happy=Math.Max(p.happy,sSmile*.65);
                if(activeCoat!=Characters.Snowball)
                    p.blush=Ease.Limit(p.blush+sSmile*.28);
            }
            if(sEar!=0)
            {
                p.earL+=sEar;
                p.earR+=sEar*.65;
                double sSpread=Math.Max(0,sEar);
                p.spreadL+=sSpread*.55;
                p.spreadR+=sSpread*.35;
            }
        }

        bool stationary=action=="idle"||action=="sit"||action=="loading"||action=="pet";
        bool lifted=action=="roll"||action=="purr360"||action=="spinFall"||action=="pounce"||
            action=="sleep"||action=="lieDown"||action=="wake"||action=="wash"||
            action=="earScratch"||action=="peekBug"||action=="startle"||action=="playToy"||advAct||
            (activeCoat==Characters.Snowball&&(action=="walk"||action=="run"||action=="knead"));
        feet.Plant(ref p,path,dt,paw,stationary,lifted,hold);

        p.yaw+=path.yaw;
        p.wind=Math.Max(p.wind,windSmooth);
        p.idleToyKind=activeIdleToy;
        p.idleToyTime=idleToyClock;
        p.idleToyShow=idleToyFade;
        // Stage 3 Companion overlays (zero impact when musicPeak==0 & flags false!)
        p.musicPeak=f.musicPeak;
        p.wearGlasses=f.wearGlasses;
        p.sweatDrop=f.sweatDrop;
        p.customBubble=f.customBubble;
        p.desk=desk;
        if(f.musicPeak>0.04&&action!="sleep")
        {
            double mp=Ease.Limit(f.musicPeak);
            p.look.y+=Math.Sin(step*12.5)*mp*0.18;
            p.look.z+=Math.Sin(step*6.25)*mp*0.15;
            p.offset.y+=Math.Abs(Math.Sin(step*6.25))*mp*3.6;
            p.earL-=0.10*mp*Math.Abs(Math.Sin(step*12.5));
            p.earR-=0.10*mp*Math.Abs(Math.Cos(step*12.5));
        }
        if(!string.IsNullOrEmpty(f.customBubble))
            p.call=Math.Max(p.call,0.92);
        pose=p;

        if(action=="spinFall"||action=="purr360"||action=="roll"||action=="pounce"||action=="pet"||action=="startle"||advAct)state=action;
        else if(ball)state="stretch";
        else if(paw!=0)state=paw==1?"pawLeft":paw==2?"pawRight":"pawBoth";
        else if(calling>=0)state="meow";
        else state=action;

        x=path.center.x*unit;
        y=path.center.z*unit*Axes.Below;
    }

    static double PawHitErrorPx(Kitten k,double tapX,double tapY,double unit)
    {
        V local=k.hit==2?k.pose.fr:k.hit==1?k.pose.fl:(k.pose.fl+k.pose.fr)*.5;
        double squish=Ease.Bound(k.pose.scale,.68,1.32);
        double wide=1.0/Math.Sqrt(squish);
        V world=Pursuit.Right(k.pose.yaw)*(local.x*wide)+Pursuit.Forward(k.pose.yaw)*(local.z*wide);
        double px=(k.path.center.x+k.pose.offset.x+world.x)*unit;
        double py=((k.path.center.z+k.pose.offset.z+world.z)*Axes.Below-(local.y*squish+k.pose.offset.y)*Axes.Across)*unit;
        double dx=px-tapX,dy=py-tapY;
        return Math.Sqrt(dx*dx+dy*dy);
    }

    public static void RunMotionSelfTest()
    {
        double[] dts=new double[]{1.0/30.0,1.0/60.0,1.0/120.0};
        for(int ri=0;ri<dts.Length;ri++)
        {
            double dt=dts[ri];
            int hz=(int)Math.Round(1.0/dt);

            // 1a. Step forward from SpaceGuard aside to hit exact click point (<4px) & step back with reversed gait.
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=642,y=361,asideX=0,asideY=116,
                    width=1280,height=720,unit=1.0,dpi=1.0,coat=Characters.PawBlack,
                    hasTapPoint=true,tapX=640,tapY=360,reset=true
                };
                k.Step(f); f.reset=false;
                for(int i=0;i<(int)(0.4/dt);i++){f.time+=dt;k.Step(f);}
                double homeX=k.x,homeY=k.y;
                if(homeY<450)throw new InvalidOperationException("Aside settle failed at "+hz+"Hz: homeY="+homeY);

                f.time+=dt;f.press=1;k.Step(f);f.press=0;
                bool sawHit=false,sawBack=false,sawReverseStride=false;
                double hitErr=999,hitYaw=0,prevStride=k.stride;
                int maxFrames=(int)(2.8/dt);
                for(int i=0;i<maxFrames;i++)
                {
                    f.time+=dt;k.Step(f);
                    if(k.hit!=0)
                    {
                        if(k.hit!=1)throw new InvalidOperationException("Unexpected hit paw at "+hz+"Hz: "+k.hit);
                        sawHit=true;
                        hitErr=PawHitErrorPx(k,f.tapX,f.tapY,f.unit);
                        hitYaw=k.path.yaw;
                    }
                    if(k.steppingBack)
                    {
                        if(sawBack)
                        {
                            double ds=k.stride-prevStride;
                            if(ds>0.5)ds-=1.0;
                            if(ds<-0.5)ds+=1.0;
                            if(ds<-1e-4)sawReverseStride=true;
                        }
                        sawBack=true;
                        if(Math.Abs(k.path.yaw)>1.38)
                            throw new InvalidOperationException("Pet turned away while stepping back at "+hz+"Hz: yaw="+k.path.yaw);
                    }
                    prevStride=k.stride;
                    if(sawBack&&!k.steppingBack)break;
                }
                if(!sawHit)throw new InvalidOperationException("Tap lunge never emitted hit at "+hz+"Hz");
                if(hitErr>=4.0)throw new InvalidOperationException("Tap paw error >= 4px at "+hz+"Hz: "+hitErr);
                if(Math.Abs(hitYaw)>1.34)throw new InvalidOperationException("Tap facing exceeded [-1.32,1.32] at "+hz+"Hz: "+hitYaw);
                if(!sawBack||!sawReverseStride)throw new InvalidOperationException("Step-back or reverse gait missing at "+hz+"Hz (back="+sawBack+", rev="+sawReverseStride+")");
                double returnErr=Math.Sqrt((k.x-homeX)*(k.x-homeX)+(k.y-homeY)*(k.y-homeY));
                if(returnErr>6.0)throw new InvalidOperationException("Step-back failed to return to aside spot at "+hz+"Hz: err="+returnErr);
            }

            // 1b. SafeClickClearance lunge (<4px) + step-back restores clearance + immediate cancel on new input.
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=640,y=360,width=1280,height=720,unit=1.0,dpi=1.0,
                    coat=Characters.Solalion,safeClickClearance=true,reset=true
                };
                k.Step(f);f.reset=false;
                f.time+=dt;f.press=2;k.Step(f);f.press=0;
                bool sawHit=false,enteredBack=false;
                double hitErr=999;
                for(int i=0;i<(int)(2.0/dt);i++)
                {
                    f.time+=dt;k.Step(f);
                    if(k.hit==2){sawHit=true;hitErr=PawHitErrorPx(k,f.x,f.y,f.unit);}
                    if(k.steppingBack)
                    {
                        enteredBack=true;
                        // Interrupt immediately with new mouse move.
                        f.x+=40;f.time+=dt;k.Step(f);
                        if(k.steppingBack)
                            throw new InvalidOperationException("steppingBack did not cancel immediately on mouse move at "+hz+"Hz");
                        break;
                    }
                }
                if(!sawHit||hitErr>=4.0)throw new InvalidOperationException("SafeClickClearance hit failed at "+hz+"Hz: err="+hitErr);
                if(!enteredBack)throw new InvalidOperationException("SafeClickClearance never entered steppingBack at "+hz+"Hz");
            }

            // 1c. HiDPI (unit=1.5) aside lunge hits <4px and leftHeld/pointerText/pointerPrecise interrupt steppingBack & suppress pounce.
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=900,y=540,asideX=0,asideY=150,
                    width=1920,height=1080,unit=1.5,dpi=1.5,coat=Characters.PawSilver,
                    hasTapPoint=true,tapX=898,tapY=538,reset=true
                };
                k.Step(f);f.reset=false;
                for(int i=0;i<(int)(0.3/dt);i++){f.time+=dt;k.Step(f);}
                f.time+=dt;f.press=1;k.Step(f);f.press=0;
                bool sawHit=false,enteredBack=false;
                double hitErr=999;
                for(int i=0;i<(int)(2.2/dt);i++)
                {
                    f.time+=dt;k.Step(f);
                    if(k.hit==1){sawHit=true;hitErr=PawHitErrorPx(k,f.tapX,f.tapY,f.unit);}
                    if(k.steppingBack)
                    {
                        enteredBack=true;
                        f.leftHeld=true;f.pointerText=true;f.pointerPrecise=false;
                        f.time+=dt;k.Step(f);
                        if(k.steppingBack)
                            throw new InvalidOperationException("leftHeld did not interrupt steppingBack at "+hz+"Hz");
                        f.pointerText=false;f.pointerPrecise=true;
                        f.time+=dt;k.Step(f);
                        break;
                    }
                }
                if(!sawHit||hitErr>=4.0)throw new InvalidOperationException("HiDPI tap lunge hit failed at "+hz+"Hz: err="+hitErr);
                if(!enteredBack)throw new InvalidOperationException("HiDPI tap lunge never entered steppingBack at "+hz+"Hz");
            }

            // 2. Top-edge screen margin clamp: clicking near y=40 must NOT pull pet above y=82!
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=640,y=40,asideX=0,asideY=130,
                    width=1280,height=720,unit=1.0,dpi=1.0,coat=Characters.PawSiamese,reset=true
                };
                k.Step(f);f.reset=false;
                f.time+=dt;f.press=1;k.Step(f);f.press=0;
                bool sawHit=false;
                double minY=k.y;
                for(int i=0;i<(int)(1.0/dt);i++)
                {
                    f.time+=dt;k.Step(f);
                    if(k.hit==1)sawHit=true;
                    if(k.y<minY)minY=k.y;
                }
                if(!sawHit)throw new InvalidOperationException("Top-edge click failed to emit hit at "+hz+"Hz");
                if(minY<82.0)throw new InvalidOperationException("Top-edge clamp violated at "+hz+"Hz: minY="+minY);
            }

            // 3a. Double-click: 2 hits spaced 0.20..0.38s with smooth paw chaining (no snap cut at 0.68).
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=640,y=360,width=1280,height=720,unit=1.0,dpi=1.0,
                    coat=Characters.PawOrange,reset=true
                };
                k.Step(f);f.reset=false;
                double t0=f.time;
                double hit1=-1,hit2=-1;
                bool sentSecond=false;
                double maxChainJump=0;
                V prevFl=k.pose.fl;
                bool prevChained=false;
                f.time+=dt;f.press=1;k.Step(f);f.press=0;
                prevFl=k.pose.fl;
                for(int i=0;i<(int)(1.2/dt);i++)
                {
                    f.time+=dt;
                    if(!sentSecond&&f.time-t0>=0.14){f.press=1;sentSecond=true;}
                    k.Step(f);
                    f.press=0;
                    if(!prevChained&&k.swatChained)
                    {
                        double jumpL=(k.pose.fl-prevFl).Length;
                        if(jumpL>maxChainJump)maxChainJump=jumpL;
                    }
                    prevChained=k.swatChained;
                    prevFl=k.pose.fl;
                    if(k.hit==1)
                    {
                        if(hit1<0)hit1=f.time;
                        else if(hit2<0)hit2=f.time;
                    }
                }
                if(hit1<0||hit2<0)throw new InvalidOperationException("Double-click did not emit 2 hits at "+hz+"Hz");
                double gap=hit2-hit1;
                if(gap<0.20||gap>0.38)throw new InvalidOperationException("Double-click hit interval out of [0.20,0.38] at "+hz+"Hz: "+gap);
                if(maxChainJump>12.0)throw new InvalidOperationException("Double-click chain paw snap at "+hz+"Hz: "+maxChainJump);
            }

            // 3b. Rapid-fire burst (>2 clicks): drains quickly without multi-second lag.
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=640,y=360,width=1280,height=720,unit=1.0,dpi=1.0,
                    coat=Characters.PawBlack,reset=true
                };
                k.Step(f);f.reset=false;
                double start=f.time;
                int sent=0,hits=0;
                double lastHit=start;
                for(int i=0;i<(int)(1.6/dt);i++)
                {
                    f.time+=dt;
                    if(sent<5&&f.time-start>=sent*0.09){f.press=1;sent++;}
                    k.Step(f);
                    f.press=0;
                    if(k.hit!=0){hits++;lastHit=f.time;}
                }
                if(hits<4)throw new InvalidOperationException("Rapid-fire burst dropped hits at "+hz+"Hz: hits="+hits);
                if(lastHit-start>1.25)throw new InvalidOperationException("Rapid-fire burst lagged too long at "+hz+"Hz: "+(lastHit-start));
            }

            // 3c. Near-simultaneous left + right (<0.039s, swatTime < 0.20) merges into pawBoth (3).
            {
                var k=new Kitten();
                var f=new FrameInput
                {
                    time=1.0,dt=dt,x=640,y=360,width=1280,height=720,unit=1.0,dpi=1.0,
                    coat=Characters.PawWhite,reset=true
                };
                k.Step(f);f.reset=false;
                double t0=f.time;
                f.time+=dt;f.press=1;k.Step(f);f.press=0;
                bool sentRight=false;
                int hits=0,lastPaw=0;
                for(int i=0;i<(int)(0.8/dt);i++)
                {
                    f.time+=dt;
                    if(!sentRight&&f.time-t0>=Math.Max(dt,0.024)){f.press=2;sentRight=true;}
                    k.Step(f);
                    f.press=0;
                    if(k.hit!=0){hits++;lastPaw=k.hit;}
                }
                if(hits!=1||lastPaw!=3)throw new InvalidOperationException("L+R chord failed to merge to pawBoth at "+hz+"Hz: hits="+hits+", paw="+lastPaw);
            }
        }

        // 4. Micro social reactions while sitting/idle: moves gaze/head/smile/ears without moving locked feet or resetting rest; blocked when busy.
        {
            var k=new Kitten();
            var f=new FrameInput
            {
                time=1.0,dt=0.02,x=640,y=360,width=1280,height=720,unit=1.0,dpi=1.0,
                coat=Characters.PawCalico,allowSleep=false,reset=true
            };
            k.Step(f);f.reset=false;
            for(int i=0;i<160;i++){f.time+=0.02;k.Step(f);} // settle into sit (rest > 2.5)
            if(k.action!="sit")throw new InvalidOperationException("Social test failed to reach sit: "+k.action);
            double rest0=k.rest,x0=k.x,y0=k.y,lookX0=k.pose.look.x,lookZ0=k.pose.look.z,earL0=k.pose.earL;
            V fl0=k.pose.fl,fr0=k.pose.fr,bl0=k.pose.bl,br0=k.pose.br;
            f.socialTurn=0.38;f.socialTilt=0.14;f.socialSmile=0.72;f.socialEar=0.22;
            f.time+=0.02;k.Step(f);
            if(Math.Abs(k.x-x0)>1e-6||Math.Abs(k.y-y0)>1e-6)
                throw new InvalidOperationException("Social glance shifted pet center");
            if((k.pose.fl-fl0).Length>1e-3||(k.pose.fr-fr0).Length>1e-3||(k.pose.bl-bl0).Length>1e-3||(k.pose.br-br0).Length>1e-3)
                throw new InvalidOperationException("Social glance moved locked feet");
            if(k.rest<=rest0)
                throw new InvalidOperationException("Social glance reset rest timer");
            if(k.pose.look.x-lookX0<0.25||k.pose.look.z-lookZ0<0.08||k.pose.earL-earL0<0.15||k.pose.happy<0.40)
                throw new InvalidOperationException("Social glance did not apply to pose");
            // Busy must block social micro-reactions.
            f.busy=true;f.time+=0.02;k.Step(f);
            if(Math.Abs(k.pose.look.x-lookX0)>0.15)
                throw new InvalidOperationException("Social glance was not gated when busy=true");
        }

        // 4b. A long run ends before the pet rests: no sitting, lying, sleeping or waiting pose may glide across the screen.
        for(int mode=0;mode<3;mode++)
        {
            var k=new Kitten();
            var f=new FrameInput
            {
                time=1.0,dt=1.0/60.0,x=3700,y=900,width=3840,height=1080,unit=0.45,dpi=1.0,coat=Characters.PawBlack,
                allowSleep=true,fastRest=mode==1,busy=mode==2,disabledReactions=ReactionFlags.IdleQuirks,reset=true
            };
            k.Step(f);f.reset=false;
            f.x=100;f.y=500;
            bool rested=false;
            for(int i=0;i<60*16;i++)
            {
                double x0=k.x,y0=k.y;
                f.time+=f.dt;k.Step(f);
                bool resting=k.action=="sit"||k.action=="lieDown"||k.action=="sleep"||k.action=="loading";
                double speed=Math.Sqrt((k.x-x0)*(k.x-x0)+(k.y-y0)*(k.y-y0))/(f.unit*f.dt);
                if(i>0&&resting&&speed>30)
                    throw new InvalidOperationException("Pet glides while in "+k.action+" (mode "+mode+"): "+speed.ToString("F0")+" units/s at "+(i*f.dt).ToString("F2")+"s");
                rested=resting;
            }
            if(!rested)throw new InvalidOperationException("Pet never rested after a long run (mode "+mode+"): "+k.action);
        }

        // 5. All 42/42 characters (including Snowball, Chloe, Rakko, Momonga) hit tap point < 4.0px on left/right/both at 100% AND 200% HiDPI!
        double[] testDpis=new double[]{1.0,2.0};
        for(int di=0;di<testDpis.Length;di++)
        {
            double tdpi=testDpis[di];
            double tunit=tdpi==2.0?2.12:1.0;
            for(int cid=0;cid<Characters.Count;cid++)
            {
                for(int btn=1;btn<=3;btn++)
                {
                    var k=new Kitten();
                    var f=new FrameInput
                    {
                        time=1.0,dt=1.0/60.0,x=642*tdpi,y=361*tdpi,asideX=0,asideY=116*tdpi,
                        width=1280*tdpi,height=720*tdpi,unit=tunit,dpi=tdpi,coat=cid,
                        hasTapPoint=true,tapX=640*tdpi,tapY=360*tdpi,reset=true
                    };
                    k.Step(f);f.reset=false;
                    for(int i=0;i<24;i++){f.time+=f.dt;k.Step(f);}
                    f.time+=f.dt;f.press=btn;k.Step(f);f.press=0;
                    bool sawHit=false;
                    double hitErr=999;
                    for(int i=0;i<150;i++)
                    {
                        f.time+=f.dt;k.Step(f);
                        if(k.hit!=0)
                        {
                            sawHit=true;
                            hitErr=PawHitErrorPx(k,f.tapX,f.tapY,f.unit);
                            break;
                        }
                    }
                    if(!sawHit||hitErr>=4.0)
                        throw new InvalidOperationException("Tap accuracy failed for coat "+cid+" ("+Characters.Get(cid).Key+") dpi="+tdpi+" btn="+btn+": sawHit="+sawHit+", err="+hitErr.ToString("F2"));
                }
            }
        }
    }
}

