using System;

internal static partial class Moves
{
    static V CounterStep(V foot,double angle)
    {
        return new V(foot.x*Math.Cos(angle)-foot.z*Math.Sin(angle),foot.y,
            foot.z*Math.Cos(angle)+foot.x*Math.Sin(angle));
    }
    // The strike is an overlay. A walking kitten can swat without resetting
    // its stride; the other three paws counter-rotate to support the wind-up.
    public static void Swat(ref Posture p,int paw,double t,double facing,double moving)
    {
        bool pair=paw==3;
        int sign=paw==2?-1:1;
        int hand=sign==1?0:1;
        double turn=sign*facing;
        double rear=1-Fade(turn,-.68,.68)*Fade(turn,2.22,1.53);
        double coil=pair?Hold(t,0,.084,.086,.27):0;
        double up=pair?Fade(t,.075,.265):Fade(t,0,.24);
        double down=Ease.Limit((t-(pair?.27:.24))/(pair?.13:.16));
        down*=down;
        double high=up*(1-down), press=down*(1-Fade(t,pair?.58:.565,.765));
        double wind=pair?-.663*Math.Sin(facing)*Hold(t,.04,.25,.276,.4):sign*.419*rear*high;
        double mass=1-.55*moving;
        double push=Hold(t,.4,.536,.54,.619);
        double recovering=Fade(t,pair?.58:.55,.775);
        double shift=pair?0:sign*(-4*high+2*press);
        double arch=high*(pair?13.5:6.5)-(pair?4.5*coil:0);
        p.yaw+=wind*(1-.6*moving);
        p.hips+=new V(0,(pair?-7*Ease.Limit(coil+high):-7*high-1.5*press),
            (pair?3.1:L(1.5,3.5,rear))*high+(pair?5.5:4.5)*press)*mass;
        p.chest+=new V(shift,arch-press*(pair?10:9)-push*(pair?.86:.7),
            high*(pair?-14:-12+5*rear)+(pair?-.5*coil:0)+4*press)*(1-.3*moving);
        double headUp=(pair?12:4)*high-7*coil;
        double recover=down*(1-Fade(t,pair?.58:.55,1));
        double load=down*(1-Fade(t,pair?.56:.54,.87));
        p.head+=new V(pair?0:-9*sign*high,headUp-load*(pair?16:14)-push*(pair?1.45:1),
            (pair?-14:-11+2.5*rear)*high+(pair?3:2)*load)*(1-.15*moving);
        p.look+=new V(pair?0:sign*((.07-.04*rear)*high+.105*press),
                    pair?.107*coil-.07*high+.28*load:.033*high+.245*load,
                    pair?0:sign*(-(.24+.04*rear)*high+.09*press));
        if(!pair)p.chestTilt+=sign*.174*(high+.67*press);
        double ear=pair?.18*high+.14*coil+.54*load-.09*Bump(t,.66,.08):.16*high+.46*load-.08*Bump(t,.64,.08);
        p.earL+=ear;p.earR+=ear;
        p.spreadL+=.17*load;p.spreadR+=.17*load;
        // Elastic squash-and-stretch: lengthen at peak windup, compress on impact, rebound softly.
        double squash=Bump(t,.44,.075)*(pair?.09:.06);
        double rebound=Bump(t,.60,.085)*(pair?.035:.022);
        p.scale*=1+(pair?.062:.035)*high-squash+rebound;
        p.spark=Math.Max(p.spark,Ease.Limit((high+press)*.95));
        p.blush=Math.Max(p.blush,.48*Ease.Limit(high+press));
        double tailAction=Hold(t,.29,.46,.59,.83);
        p.tailRise+=pair?-.42*Hold(t,.13,.31,.34,.45)+.44*tailAction:.22*tailAction;
        p.tailSide+=pair?0:sign*(-.19*high+.10*press);
        p.hook+=pair?.42*high:sign*(-.18*high+.28*press);
        double pull=Ease.Limit((t-(pair?.57:.55))/(pair?.43:.45));
        double recoil=7.4*Math.Pow(Lift(pull),1.45);
        double recovery=1-Math.Pow(1-pull,2.3);
        double flare= t<.4?0:Math.Pow(Ease.Limit(1-(t-.4)/.34),1.25);
        for(int i=0;i<4;i++)
        {
            double side=i%2==0?1:-1;
            if(i<2&&(i==hand||pair))
            {
                V start=p.Foot(i);
                V raise=pair?new V(39*side,58,9):new V((27+11*rear)*side,47+8*rear,25.6-15.6*rear);
                V contact=new V(side*(pair?7.5:5),0,40+(pair?0:.6*push));
                V takeoff=V.Mix(start,raise,high)+new V(side*1.4,5.2,2)*coil;
                V goal=V.Mix(contact,start,recovery)+V.Y*recoil;
                p.Put(i,V.Mix(takeoff,goal,down));
                double curl=.52*coil+(pair?.26:.24-.06*rear)*high+.08*recoil;
                if(i==0){p.curlFL=curl;p.slapL=flare;}else{p.curlFR=curl;p.slapR=flare;}
            }
            else
            {
                V foot=p.Foot(i);
                V planted=CounterStep(foot,wind);
                if(i<2)planted.z-=press;
                p.Put(i,V.Mix(planted,foot,moving));
            }
        }
    }

    public static Posture Roll(double phase)
    {
        Posture p=Posture.Stand();
        p.pitch=Ease.Tau*phase;
        p.pivot=22;
        p.offset.y=2*Ease.Smooth(.5+.5*C(phase-.36));
        p.hips=new V(0,18,-10);p.chest=new V(0,26,0);
        p.head=new V(0,21,14);p.look.y=.56;
        p.fl=new V(7,3,6);p.fr=new V(-7,3,6);
        p.bl=new V(9,2,-2);p.br=new V(-9,2,-2);
        p.curlFL=p.curlFR=p.curlBL=p.curlBR=1;
        p.Tail(-2.01,0,-2.09,0);p.ground=0;
        p.Ears(1.17,0);
        return p;
    }

    public static void Call(ref Posture p,double age,double volume)
    {
        double t=Ease.Limit(age/1.1);
        double voice=Hold(t,.018,.178,.71,.98);
        double lift=voice*(.78+.22*volume)-.12*Bump(t,.035,.051);
        p.hips.y-=1.5*lift;
        p.chest+=new V(0,3,1.5)*lift;
        p.head+=new V(0,6,3)*lift;
        p.look.y-=.335*lift;
        p.look.z+=.033*S(t*2.7-.34)*voice;
        p.earL+=.35*voice;p.earR+=.35*voice;
        p.spreadL+=.28*voice;p.spreadR+=.28*voice;
        p.tailRise=L(p.tailRise,1.15,voice);
        p.bend=L(p.bend,.44,voice);
        p.happy=Hold(t,.048,.144,.79,.96);
        p.mouth=Hold(t,.065,.165,.79,.94)*(.97+.06*S(t*7));
        p.call=Hold(t,.09,.174,.79,.94);
        p.phase=t;
    }
    public static void Carry(ref Posture p,double time,double weight)
    {
        Posture q=p;
        // Playful kitten pounce-crouch: alternating gentle paw batting on the
        // yarn ball, eager rump wiggle, perked ears and excited tail swish.
        double t=time/2.2,sway=S(t),bob=sway*sway;
        double bat=S(time*2.6),batL=Math.Max(0,bat),batR=Math.Max(0,-bat);
        q.hips=new V(2.1*sway,32.5+.8*bob,-20.75+.9*C(t));
        q.chest=new V(-.8*bat,18.0+1.1*bob,11.6-.75*bob);
        q.head=new V(-.9*bat,40.8+1.3*bob,19.8-.75*bob);
        q.hipTilt=.12*sway;
        q.chestTilt=.11*bat;
        q.look=new V(.07*sway,.085+.04*bob,.09*sway);
        q.fl=new V(6.6,12.5+3.6*batL,40+2.2*batL);
        q.fr=new V(-6.6,12.5+3.6*batR,40+2.2*batR);
        q.bl.z-=5;q.br.z-=5;
        q.Tail(1.32+.08*bob,.28*sway,.62,-.14+.28*C(t));
        q.ripple=.22;q.wave=Ease.Tau*t*1.5;
        q.tiltTip=.45*S(t*1.5-.2);
        q.Ears(.20+.06*bob,.16);
        q.open=1-Bump(Ease.Fraction(t),.5,.04);
        q.curlFL=.42+.28*batL;q.curlFR=.42+.28*batR;
        q.spark=.88;q.blush=.56;q.smile=.75;
        q.stretch=1;
        p=Posture.Mix(p,q,.9*weight);
        p.fl=V.Mix(p.fl,q.fl,weight);
        p.fr=V.Mix(p.fr,q.fr,weight);
    }

    public static Posture Wake(double t)
    {
        Posture p=Sleep(0);
        double peek=Fade(t,.01,.128),rise=Fade(t,.18,.338),bow=Fade(t,.34,.5),up=Fade(t,.604,.752);
        double yawn=Hold(t,.37,.44,.51,.59);
        p.snooze=1-Fade(t,0,.05);
        p.head.y+=10*peek;p.look=V.Mix(p.look,new V(.45,0,.07),peek);
        p=Posture.Mix(p,Posture.Stand(),rise);
        p.open=Ease.Limit(.52*peek-.45*Bump(t,.175,.042)+.14*rise-.66*bow+.46*up+.54*Fade(t,.865,.935)-.43*Bump(t,.85,.057));
        p.hips.y=L(12,22,Fade(t,.209,.367))+11.5*bow-4.8*up;
        p.hips.z=L(-15,-14,rise)-5.0*bow+2.2*up;
        p.chest=V.Mix(new V(-2,12,5),new V(0,19,7),rise)+new V(0,-7.2,0)*bow;
        p.head=V.Mix(new V(4,p.head.y,22),new V(0,39.5,18),rise)+new V(0,-14.0,3.2)*bow;
        p.look.y+=.06*rise-.31*bow;
        p.scale=1+.04*bow*(1-up);
        p.mouth=.62*yawn;
        p.happy=.55*yawn;
        p.blush=.48*yawn;
        p.tailRise=-.17+1.90*Fade(t,.237,.524);
        p.tailSide=1.47*(1-Fade(t,.218,.449));
        p.bend=.98*Fade(t,.21,.419)-.25*Fade(t,.5,.65);
        p.hook=2.44-2.88*Fade(t,.225,.421);
        p.tiltTip=.42*yawn*S(t*14);
        p.fl.z=p.fr.z=9+9*rise+22*Fade(t,.32,.502);
        p.fl.y=4*Bump(t,.30,.07)+5*Bump(t,.669,.067);
        p.fr.y=3*Bump(t,.325,.07)+4*Bump(t,.695,.063);
        p.bl.z=p.br.z=L(p.bl.z,-18,rise);
        double open=p.open,mouth=p.mouth,happy=p.happy,blush=p.blush;
        p=Posture.Mix(p,Idle(0),up);
        p.open=open;p.mouth=mouth;p.happy=happy;p.blush=blush;
        double shake=Hold(t,.747,.785,.875,.923)*S(t*16.5+.24);
        p.look.x+=shake*.21;p.look.z+=shake*.25;
        p.earL+=shake*.32;p.earR-=shake*.32;
        p.spreadL+=Math.Abs(shake)*.22;p.spreadR+=Math.Abs(shake)*.22;
        p.head.y+=Bump(t,.766,.132)*2.2;
        return p;
    }


    static double RoundedTurn(double time,double start,double end,double ease)
    {
        // Constant speed through the middle; finite acceleration on both ends.
        double t=Ease.Bound(time-start,0,end-start),d=end-start;
        double w=t<ease?t*t/(2*ease):t>d-ease?d-ease-(d-t)*(d-t)/(2*ease):t-.5*ease;
        return w/(d-ease);
    }
    static void Prance(ref Posture p,double step,double weight)
    {
        for(int i=0;i<4;i++)
        {
            double side=(i==0||i==3)?1:-1;
            double phase=step-.017*i;
            double angle=weight*.27*S(phase*2);
            V paw=CounterStep(p.Foot(i),angle*side);
            paw.y=weight*12*Math.Max(0,-side*C(phase));
            p.Put(i,paw);
        }
    }
    public static Posture Purr(double t)
    {
        Posture p=Posture.Stand();
        double wind=Bump(t,.076,.081),up=Hold(t,.087,.179,.795,.948);
        double cycle=3.9*(t-.114);
        p.yaw=Ease.Tau*RoundedTurn(t,.083,.897,.14);
        p.hips.y+=up*(2.3+.8*S(cycle+.03))-2.5*wind;
        p.chest.y+=up*(3.5+.9*S(cycle-.063))-3*wind;
        p.hips.x=-1.3*up*C(cycle);p.chest.x=-p.hips.x;
        p.hipTilt=.07*up*C(cycle);p.chestTilt=-p.hipTilt;
        p.head+=new V(0,up*(5+S(cycle+.06))-4.5*wind,-up);
        p.look=new V(.244*up,-.12*up+.12*wind,.12*up*S(t-.052));
        Prance(ref p,cycle,Hold(t,.115,.164,.834,.917));
        p.Tail(.873+.698*Hold(t,.055,.17,.85,.979),0,L(.83,.1,up),-.4-.18*up+.15*up*C(cycle*2));
        p.happy=Hold(t,.08,.16,.9,.98);
        p.hearts=Hold(t,.17,.25,.88,.955);
        p.phase=t*2;
        return p;
    }

    // The tumble has four independent rhythms: spin, wobble, flop and rise.
    // Model the rapid spin with a decelerating angular velocity, not a
    // shortest-path rotation, so a dropped frame cannot reverse it.
    static double SpinAngle(double t)
    {
        if(t<.05)return -.45*Fade(t,0,.05);
        if(t<.1)return -.45+2.83*Math.Pow((t-.05)*20,1.83);
        if(t<.40)return 3*Ease.Tau-(3*Ease.Tau-2.38)*Math.Pow((.40-t)/.30,1.76);
        return 3*Ease.Tau-.611*Hold(t,.4,.617,.82,.934);
    }
    public static Posture Stumble(double t)
    {
        Posture p=Posture.Stand();
        double crouch=Fade(t,0,.05),rise=Fade(t,.05,.13),fade=Fade(t,.345,.415),spin=rise*(1-fade);
        double angle=SpinAngle(t),step=angle/Ease.Tau;
        p.offset=new V(Math.Sin(angle),0,Math.Cos(angle))*(spin*3.5);
        p.yaw=angle;
        p.roll=-.106*spin*S(t*9.5-.068);
        p.hips.y-=7*crouch-3*rise+2*fade;
        p.chest.y-=7.5*crouch-4*rise+2*fade;
        p.head.y-=11*crouch-6*rise+4*fade;
        p.look=new V(-.24*(crouch-rise),-.03*spin,.12*spin*C(t*12));
        p.Tail(.873-.35*spin,.24*(crouch-rise)-.44*spin,.83-.66*spin,-.39+.8*(crouch-rise)-1.27*spin);
        Prance(ref p,step*2.25,spin);
        p.dizzy=Fade(t,.135,.178);
        p.phase=t*5.25;
        if(t<.375)return p;
        double wobble=Hold(t,.375,.414,.50,.57);
        p.roll+=wobble*(-.16+.43*Fade(t,.431,.516));
        p.hips.x=p.chest.x=wobble*(2.7-6.7*Fade(t,.433,.511));
        p.head.x=1.32*p.hips.x;
        p.head.y+=wobble*Fade(t,.439,.51);
        p.fl.y+=wobble*17*Fade(t,.43,.51);p.bl.y+=wobble*9*Fade(t,.43,.51);
        p.tailSide+=.49*wobble*C(t*6+.33);
        p.hook+=1.4*wobble*C(t*5+.82);
        if(t<=.51)return p;
        Posture side=Posture.Stand();
        side.hips=new V(0,1,-10.5);side.chest=new V(0,1,18);
        side.head=new V(0,14,33);side.look=new V(.16,.44,.12);
        side.offset.y=7;side.roll=Math.PI/2;
        side.fl=new V(14,-16,25);side.fr=new V(-16,-10,21);
        side.bl=new V(17,-13,-16);side.br=new V(-17,-13,-13);
        double fall=Ease.Limit((t-.51)/.06);
        p=Posture.Mix(p,side,fall*fall);
        p.hips.x+=5.5*Bump(t,.555,.019);
        p.chest.x+=5.5*Bump(t,.555,.019);
        if(t>.57)
        {
            var flop=Posture.Stand();
            double toes=S(t*15),kick=C(t*13.2);
            flop.offset.y=9+4*Bump(t,.607,.037);
            flop.roll=2.618+.27*Bump(t,.61,.021);
            flop.hips=new V(-10.39,19,-7.5);flop.chest=new V(-10.39,19,20);
            flop.head=new V(-12.39,28,36);flop.look=new V(-.44,1.08,.09);
            flop.fl=new V(13.6,-19,22+2.7*toes);flop.fr=new V(-34.4,-15,22-3*kick);
            flop.bl=new V(15.6,-14,-13-3*toes);flop.br=new V(-28.4,-17.5+kick,-13+2*toes);
            flop.Tail(.44,0,.35*S(t*10-.16),-.96);
            p=Posture.Mix(side,flop,Fade(t,.57,.61));
            if(t>.82)
            {
                Posture crouched=Posture.Stand();
                crouched.hips=new V(6,11,-16.5);crouched.chest=new V(6,12,14);
                crouched.head=new V(7,31,21);crouched.offset.y=3.45;crouched.roll=.71;
                crouched.look=new V(.05,.24,.12);
                crouched.fl=new V(14,-10,21);crouched.fr=new V(-13,-8,16);
                crouched.bl=new V(15,-9,-17);crouched.br=new V(-10,-10,-17);
                double knee=Fade(t,.82,.88);
                p=Posture.Mix(flop,crouched,knee);
                p.hips.y-=3.2*Bump(t,.86,.023);p.chest.y-=3.2*Bump(t,.86,.023);
                p=Posture.Mix(p,Idle(0),Fade(t,.88,.96));
                p.roll=t<.88?p.roll:.71*(1-Fade(t,.875,.931));
                p.look.z+=.13*Bump(t,.92,.045);
            }
        }
        p.yaw=angle;p.dizzy=1-Fade(t,.852,.887);
        p.stars=Hold(t,.536,.58,.865,.896);
        p.phase=t*5.25;
        return p;
    }

    public static Posture Wash(double t)
    {
        Posture p=Sit(t*2.45,false);
        double active=Hold(t,.05,.15,.85,.96);
        // Two authentic cat-grooming cycles: dip to lick paw, then sweep up
        // over cheek and fold the ear down before springing it back up.
        double cyc=Ease.Fraction(Ease.Limit((t-.12)/.76)*2);
        double lick=Hold(cyc,0,.18,.30,.46);
        double sweep=Ease.Limit((cyc-.38)/.56);
        double arc=Lift(sweep);
        double earBrush=Bump(sweep,.48,.22);

        p.chest.y+=2.2*active;
        p.head+=new V(2.8*active-1.8*lick,-4.8*active-2.8*lick+3.0*arc,3.5*active+2.0*lick);
        p.look=new V(.32*active-.14*lick,.24*active+.22*lick-.12*arc,-.22*active-.18*arc);
        V idlePaw=p.fl;
        V lickPos=new V(13.5,35.5,29.5);
        V wipePos=new V(22.0-4.5*sweep,46+13.0*arc,20.5+4.5*Math.Cos(sweep*Math.PI));
        V pawGoal=V.Mix(wipePos,lickPos,lick);
        p.fl=V.Mix(idlePaw,pawGoal,active);
        p.curlFL=(.35+.48*lick+.35*arc)*active;
        // Fold the ear under the brushing paw, then pop back up!
        p.earL+=(.78*earBrush-.14*Bump(sweep,.78,.14))*active;
        p.spreadL+=.32*earBrush*active;
        p.mouth=.34*lick*active;
        p.happy=(.76*arc+.38*lick)*active;
        p.open=1-(.85*arc+.48*lick)*active;
        p.blush=.62*active;
        p.smile=.78*active;
        p.tiltTip=.48*S(t*2);
        return p;
    }

    public static Posture Knead(double t)
    {
        Posture p=Posture.Stand();
        double active=Hold(t,.05,.16,.84,.96);
        double step=t*4.0;
        double wave=S(step);
        double left=Math.Max(0,wave),right=Math.Max(0,-wave);
        double pressL=Math.Max(0,-wave),pressR=Math.Max(0,wave);
        p.hips=new V(-1.8*wave*active,30.2+2.2*active,-17.5);
        p.chest=new V(2.2*wave*active,20.5-2.6*active+1.8*Math.Abs(wave),13.8);
        p.head=new V(2.0*wave*active,42.5-2.8*active+1.6*Math.Abs(wave),23.8);
        p.scale=1-.028*Math.Abs(wave)*active;
        p.chestTilt=.23*wave*active;
        p.hipTilt=-.11*wave*active;
        p.look=new V(.18*active,.22*active+.06*Math.Abs(wave),.18*wave*active);
        // Alternating soft lift-and-curl vs gentle cushion press.
        p.fl=new V(8.8+1.2*pressL*active,13.5*left*active,21.5+6.2*left*active-1.2*pressL*active);
        p.fr=new V(-8.8-1.2*pressR*active,13.5*right*active,21.5+6.2*right*active-1.2*pressR*active);
        p.curlFL=(.18+.80*left)*active;
        p.curlFR=(.18+.80*right)*active;
        p.bl=new V(10.5,0,-18);p.br=new V(-10.5,0,-18);
        p.Tail(1.22,.28*wave,.62,.46*S(step*.5));
        p.ripple=.18;p.wave=Ease.Tau*t*1.5;
        p.Ears(.20*active,.18*active);
        p.happy=.86*active;
        p.open=1-.86*active;
        p.blush=.76*active;
        p.smile=.90*active;
        p.tiltTip=.56*C(step*.5);
        p.hearts=.50*Hold(t,.18,.30,.75,.90);
        p.phase=t*2;
        return p;
    }

    // Continuous 4-phase feline pounce without any branch discontinuity:
    // low predator crouch -> hind-leg push-off -> true parabolic airborne arc ->
    // front-paws-first cushioned touchdown & spring rebound.
    public static Posture Pounce(double t,double height)
    {
        Posture p=Posture.Stand();
        double coil=Hold(t,0,.13,.20,.30);
        double push=Bump(t,.29,.085);
        double u=Ease.Limit((t-.26)/.52);
        double airArc=4*u*(1-u);
        double loft=Math.Pow(Math.Max(0,airArc),.92);
        double air=Hold(t,.24,.34,.72,.82);
        double ascend=Ease.Ramp(u,.62,0)*air;
        double dive=Ease.Ramp(u,.52,1)*air;
        double frontTouch=Bump(t,.79,.075);
        double land=Bump(t,.84,.085);
        double rebound=Bump(t,.94,.055);
        double wiggle=coil*S(t*13);

        // Smooth vertical lift and spine pitch across all phases
        p.offset.y=height*loft;
        p.pitch=-.32*push-.24*ascend+.24*dive+.10*frontTouch;
        p.pivot=18;

        // Spine & head: crouch low -> lift chest on push-off -> stretch in air -> front-first absorb
        p.hips=new V(
            1.6*wiggle,
            28+4.6*coil-1.5*push-2.0*loft-4.2*land,
            -16.5-3.0*coil-2.5*push-5.2*loft-1.2*land);
        p.chest=new V(
            -.6*wiggle,
            29.5-13.5*coil+2.8*push+.8*loft-6.8*frontTouch-5.5*land,
            14-1.6*coil+2.8*push+5.2*loft+1.8*frontTouch);
        p.head=new V(
            -.6*wiggle,
            53-16.2*coil+1.5*push-5.5*loft-7.5*frontTouch-6.5*land,
            23+2.2*coil+4.5*push+8.2*loft+2.0*frontTouch);
        p.hipTilt=.13*wiggle;
        p.look=new V(0,.16*coil-.16*push-.12*ascend+.22*dive+.14*land,.06*wiggle);

        // Front paws: tucked in crouch -> reach up & out on push-off -> extend forward -> touch down FIRST
        double fLift=11*push+13*ascend-2.5*dive;
        double fReach=-3.2*coil+12*push+19*loft+5.0*frontTouch+2.5*land;
        p.fl=new V(9.0-.5*loft,Math.Max(0,fLift),17+fReach);
        p.fr=new V(-9.0+.5*loft,Math.Max(0,fLift),17+fReach);
        p.curlFL=p.curlFR=.12*coil+.28*push+.25*ascend+.12*dive;

        // Hind paws: stay grounded pushing off during launch -> trail sleekly through apex -> swing under AFTER front paws
        double bAir=Hold(t,.30,.40,.75,.85);
        double bBack=-2.2*coil-8.5*push-19*ascend-13*loft+17*dive;
        double bLift=Math.Max(0,4.5*bAir*(1-.65*dive));
        p.bl=new V(10.2-.6*loft,bLift,-17+bBack);
        p.br=new V(-10.2+.6*loft,bLift,-17+bBack);
        p.curlBL=p.curlBR=.24*bAir;

        // Tail: dips low & twitches in crouch -> streams smoothly behind in flight -> lifts gently on recovery
        double tailPitch=L(.92-.66*coil,.24+.22*dive,air);
        double tailSide=.28*wiggle*(1-air);
        double tailCurl=L(.80-.44*coil,.20+.26*loft,air);
        double tailHook=L(.46*S(t*6),.16*S(u*1.5),air);
        p.Tail(tailPitch,tailSide,tailCurl,tailHook);
        p.ripple=.24*air;
        p.wave=-Ease.Tau*u;
        p.tiltTip=.58*coil*S(t*11)*(1-air);

        // Ears, stretch/squash & expression
        p.Ears(.38*coil+.24*push+.22*ascend+.10*dive+.22*land,.26*coil+.16*air+.12*land);
        p.scale=1-.08*coil+.04*push+.10*loft-.085*land+.03*rebound;
        p.spark=Ease.Limit(coil*.85+air*.95+land*.45);
        p.blush=.42*coil+.46*air+.30*land;
        p.smile=.62;

        // Soft front-paw touchdown accent lines right as front paws meet ground
        if(t>=.76&&t<.88)
        {
            double puff=Math.Pow(Ease.Limit(1-(t-.76)/.12),1.4)*.50;
            p.slapL=p.slapR=puff;
        }
        return p;
    }

    // Easter Egg 1: Authentic feline hind-leg ear scratch!
    // Kitten tilts its head down to meet its lifted left hind paw, rapidly scratches
    // the folded ear 5 times while squinting happily, sets foot down, and shakes its head.
    public static Posture EarScratch(double t)
    {
        Posture p=Sit(t*2.4,false);
        double lean=Hold(t,.04,.16,.66,.78);
        double scratch=Hold(t,.16,.24,.62,.70);
        double thump=Math.Sin((t-.18)*Ease.Tau*7.5);
        double kick=Math.Max(0,thump)*scratch;
        double shake=Hold(t,.79,.83,.91,.96)*S((t-.79)*18);

        // Hunch & lean head down-left to meet the lifted hind foot naturally (no leg over-stretch)
        p.hips+=new V(-1.8*lean,1.5*lean,1.5*lean);
        p.chest+=new V(-2.2*lean+.6*kick,-4.2*lean-.8*kick,2.2*lean);
        p.head+=new V(8.5*lean+.9*kick,-12.5*lean-1.2*kick,3.2*lean);
        p.hipTilt=-.22*lean;
        p.chestTilt=-.18*lean+.06*kick;
        p.look=new V(
            -.32*lean+.28*shake,
            .34*lean+.06*kick,
            .48*lean+.06*kick+.36*shake);

        // Support weight steadily on front paws (right front paw slightly wider for balance)
        p.fl=new V(6.5,0,17.5);
        p.fr=new V(-10.5,0,16.5);

        // Lift left hind leg right up to the folded left ear and rapidly thump-scratch!
        V restBL=p.bl;
        V scratchBL=new V(17.5+1.8*kick,25.5+8.5*kick,5.5+4.8*kick);
        p.bl=V.Mix(restBL,scratchBL,lean);
        p.curlBL=(.32+.52*kick)*lean;

        // Fold left ear tightly under the scratching toes, then flop both ears during head shake
        p.earL+=(.88*lean+.18*kick+shake*.38);
        p.earR+=(.14*lean-shake*.38);
        p.spreadL+=.28*lean+Math.Abs(shake)*.34;
        p.spreadR+=Math.Abs(shake)*.34;

        p.Tail(.78-.12*lean,-.45*lean,.75,.48*S(t*8));
        p.tiltTip=.55*lean*S(t*12);
        p.happy=.82*lean;
        p.open=1-.85*lean;
        p.blush=.62*lean;
        p.smile=.78;
        return p;
    }

    // Easter Egg 2: Kitten suddenly spots an invisible floating speck/butterfly overhead,
    // tracks it with big sparkling eyes, rears up to bat at the air twice, then blinks innocently.
    public static Posture PeekBug(double t)
    {
        Posture p=Sit(t*2.6,false);
        double track=Hold(t,.03,.12,.78,.90);
        double rear=Hold(t,.30,.40,.66,.78);
        double bat1=Bump(t,.45,.075);
        double bat2=Bump(t,.59,.075);
        double sweep=S((t-.05)*1.25);

        // Lift chest & gaze upward tracking the imaginary floating butterfly
        p.hips.y+=1.2*rear;
        p.chest+=new V(1.6*sweep*track,6.8*rear,-1.8*rear);
        p.head+=new V(2.4*sweep*track,7.2*rear+1.5*track,-2.2*rear);
        p.chestTilt=.14*sweep*track;
        p.look=new V(
            .38*sweep*track,
            -.38*track-.14*rear,
            .20*sweep*track);
        p.gazeX=.55*sweep*track;
        p.gazeY=-.78*track;

        // Alternating cute upward air-swats with front paws
        V idleL=p.fl,idleR=p.fr;
        V upL=new V(12+3*bat1,34+15*bat1,22+6*bat1);
        V upR=new V(-12-3*bat2,34+15*bat2,22+6*bat2);
        p.fl=V.Mix(idleL,upL,Ease.Limit(rear*.75+bat1));
        p.fr=V.Mix(idleR,upR,Ease.Limit(rear*.75+bat2));
        p.curlFL=(.28+.55*bat1)*Ease.Limit(rear+bat1);
        p.curlFR=(.28+.55*bat2)*Ease.Limit(rear+bat2);

        // Innocent double-blink at the end ("nothing happened!")
        double blinkEnd=Bump(t,.85,.032)+Bump(t,.93,.032);
        p.open=Ease.Limit(1-.92*blinkEnd);
        p.Ears(.26*track+.12*rear,.24*track);
        p.Tail(.75+.25*track,.35*sweep*track,.72,.45*S(t*7));
        p.tiltTip=.58*track*S(t*10);
        p.spark=Ease.Limit(.95*track);
        p.blush=.52*track+.35*rear;
        p.smile=.72;
        p.pupil=.95*track;
        return p;
    }

    // Blissful petting / head-scritches reaction: leans cheek and crown affectionately
    // into the cursor, closes eyes into happy crescents, arches gently with purr breathing,
    // raises a swaying question-mark tail, and emits warm hearts.
    public static Posture Pet(double time,double lean,bool sitting)
    {
        Posture p=sitting?Sit(time*.85,false):Idle(time*.85);
        double sway=S(time*.55);
        double purr=S(time*4.2);
        double tilt=Ease.Bound(lean,-1,1);

        if(sitting)
        {
            p.chest+=new V(1.6*tilt,2.0+.55*purr,1.5);
            p.head+=new V(3.8*tilt+1.0*sway,2.6+.45*purr,2.2);
            p.chestTilt=.14*tilt;
            p.look=new V(-.18*tilt,-.24+.04*purr,.28*tilt+.08*sway);
            p.Tail(.42,2.15+.16*sway,.48,-1.65+.38*S(time*.9));
        }
        else
        {
            p.hips+=new V(-1.0*tilt,1.8+.45*purr,1.2);
            p.chest+=new V(1.8*tilt,3.2+.65*purr,.6);
            p.head+=new V(3.6*tilt+1.0*sway,3.0+.50*purr,1.6);
            p.chestTilt=.15*tilt;
            p.hipTilt=-.08*tilt;
            p.look=new V(-.20*tilt,-.26+.04*purr,.30*tilt+.08*sway);
            p.Tail(1.24,.22*sway,.58,.44*S(time*1.1));
        }
        p.Ears(.24+.04*purr,.28);
        p.tiltTip=.46*S(time*1.3);
        p.scale=1+.024*purr;
        p.happy=.94;
        p.open=.08;
        p.blush=.86;
        p.smile=.96;
        p.hearts=.84;
        p.phase=time*1.15;
        return p;
    }

    // Sudden surprise mini-hop ("Halloween cat" quick arch): brief arched spine,
    // crisp small vertical hop, airplane ears, puffed upright tail, wide hunter pupils,
    // then cushioned landing and quick composed recovery.
    public static Posture Startle(double t)
    {
        Posture p=Posture.Stand();
        double pop=Hold(t,0,.12,.30,.52);
        double hop=Lift(Ease.Limit((t-.05)/.34));
        double land=Bump(t,.44,.09);

        p.offset.y=17*hop;
        p.hips=new V(0,28+6.8*pop-3.5*land,-16.5+4.6*pop);
        p.chest=new V(0,29.5+4.8*pop-4.8*land,14-3.8*pop);
        p.head=new V(0,53-3.5*pop-5.2*land,23+2.8*pop);
        p.look=new V(0,.14*pop,.06*S(t*9)*pop);

        // Paws splay slightly during the crisp startled jump
        p.fl=new V(11.5,6*hop,16.5+3*pop);
        p.fr=new V(-11.5,6*hop,16.5+3*pop);
        p.bl=new V(12.2,5*hop,-15.5-2*pop);
        p.br=new V(-12.2,5*hop,-15.5-2*pop);
        p.curlFL=p.curlFR=p.curlBL=p.curlBR=.35*hop;

        p.Ears(.55*pop+.18*land,.52*pop+.14*land);
        p.Tail(1.48*pop+.87*(1-pop),0,1.25*pop+.83*(1-pop),-.25*pop);
        p.scale=1+.06*hop-.08*land;
        p.open=1.08;
        p.pupil=Ease.Limit(pop*1.1);
        p.spark=Ease.Limit(pop);
        p.blush=.25*pop;
        return p;
    }

    // Snowball signature #1: Pulls out his 3D ORANGE CARROT KEY, waves it triumphantly with his
    // iconic manic wide-open laugh, then aggressively chomps it like a tiny mob boss!
    public static Posture SnowballCarrotChomp(double t)
    {
        Posture p=Posture.Stand();
        double show=Hold(t,.02,.14,.84,.98);
        double laughPhase=Hold(t,.08,.18,.44,.54);
        double chompPhase=Hold(t,.50,.60,.82,.92);
        double chomp=Math.Abs(S(t*13.0))*chompPhase;
        double bob=S(t*4.5)*show;
        p.hips=new V(0,20.5-1.2*chomp,-5.0);
        p.chest=new V(.6*bob,29.5+2.0*laughPhase-1.4*chomp,1.5);
        p.head=new V(.8*bob,49.0+3.2*laughPhase-2.6*chomp,4.0+1.5*chomp);
        p.look=new V(-.12*laughPhase+.08*S(t*7)*chompPhase,-.16*laughPhase+.18*chomp,.14*laughPhase-.08*chomp);
        // Left paw lifts high beside cheek displaying the 3D Orange Carrot Key; right paw clenched at chest!
        p.fl=new V(14.0-5.5*chompPhase,25.5+4.5*laughPhase-3.5*chomp,14.5+3.0*chompPhase);
        p.fr=new V(-6.5,8.5+2.0*laughPhase,14.0);
        p.bl=new V(10.5,0,-2.0);
        p.br=new V(-10.5,0,-2.0);
        p.Ears(.08+.12*chomp-.10*laughPhase,.14+.12*laughPhase);
        p.scale=1+.04*laughPhase-.03*chomp;
        p.snowCarrot=show;
        p.snowManic=laughPhase;
        p.snowPsycho=chompPhase*.78;
        p.mouth=Ease.Limit(laughPhase*.95+chomp*.85);
        p.snowNose=S(t*18.0)*show;
        p.spark=Ease.Limit(show*.9);
        p.call=Hold(t,.14,.22,.42,.50);
        p.phase=t;
        return p;
    }

    // Snowball signature #2: Full Sewer-Scene Password Rant -> Instant Angelic Switch (00:18.6 - 00:31.3)!
    // 1) Heavy-lidded sarcastic eye-roll -> 2) Head-sink Squeezed-shut scream with wide arms & foot thump ->
    // 3) True 28-deg forward Lunge-Scream with Kubrick stare & sonic ripples -> 4) Split-second head-tilted "Follow me!" grin!
    public static Posture SnowballBossThump(double t)
    {
        Posture p=Posture.Stand();
        double heavyPh=Hold(t,.02,.08,.24,.30);
        double sqzPh=Hold(t,.28,.34,.50,.55);
        double lungePh=Hold(t,.52,.57,.74,.78);
        double angelPh=Hold(t,.77,.81,.95,1.0);
        double thump=Math.Max(0,S(t*14.0))*Hold(t,.30,.34,.54,.58);
        double jitter=S(t*30.0)*(sqzPh*.9+lungePh*.6);
        double lungeHop=Lift(Ease.Limit((t-.52)/.16))*8.5;
        p.offset.y=lungeHop;
        // True aggressive 28-deg forward body lean during Lunge Scream!
        p.pitch=.34*lungePh-.06*sqzPh;
        p.hips=new V(.5*jitter,20.5-2.0*thump-1.2*sqzPh,-4.5-2.5*lungePh);
        p.chest=new V(-.5*jitter,29.0-2.0*sqzPh+1.4*lungePh-1.5*thump,1.5+5.5*lungePh);
        // Head sinks tightly into shoulders during Squeeze Scream (00:25.2) and thrusts forward on Lunge (00:28.1)!
        p.head=new V(.9*jitter,47.5-5.2*sqzPh+1.2*lungePh-1.8*thump,3.8+9.5*lungePh);
        // Kubrick downward head pitch on Psycho Lunge + sweet ~9-deg innocent head tilt on Angelic Switch!
        p.look=new V(.12*S(t*6.5)*heavyPh+.08*jitter,
            .15*heavyPh+.14*sqzPh+.16*lungePh-.08*angelPh,
            .10*S(t*5.0)*heavyPh-.16*angelPh);
        // Arms spread clearly outside silhouette during Squeeze Scream & Lunge; tucked sweetly under chin on Angelic Switch!
        double wave=S(t*12.0)*heavyPh;
        p.fl=new V(5.0+14.5*sqzPh+12.5*lungePh+5.5*heavyPh+2.5*wave,10.0+6.5*sqzPh+9.0*lungePh+4.5*heavyPh,11.0+7.5*lungePh+4.0*sqzPh);
        p.fr=new V(-5.0-14.5*sqzPh-12.5*lungePh-5.5*heavyPh+2.5*wave,10.0+6.5*sqzPh+9.0*lungePh+4.5*heavyPh,11.0+7.5*lungePh+4.0*sqzPh);
        p.bl=new V(7.4,0,-2.0-7.5*lungePh);
        p.br=new V(-7.8,10.5*thump,2.5*thump+3.5*lungePh);
        p.earL=.10*heavyPh+.30*sqzPh+.40*lungePh-.06*angelPh;
        p.earR=.18*heavyPh+.38*sqzPh+.48*lungePh+.06*angelPh;
        p.spreadL=.18*sqzPh+.22*lungePh;
        p.spreadR=.24*sqzPh+.28*lungePh+.10*angelPh;
        p.scale=1+.05*lungePh-.06*sqzPh+.035*angelPh;
        p.snowHeavyLids=heavyPh;
        p.snowSqueeze=sqzPh;
        p.snowPsycho=lungePh;
        p.snowManic=angelPh;
        p.mouth=Ease.Limit(.55*heavyPh+.90*sqzPh+.95*lungePh+.85*angelPh);
        p.snowAngerFx=Ease.Limit(sqzPh*.55+lungePh);
        p.snowDust=Ease.Limit(Math.Max(thump*.85,Bump(t,.68,.09)));
        p.snowSparkle=angelPh;
        p.snowNose=S(t*22.0)*(sqzPh+lungePh+angelPh*.5);
        p.spark=Ease.Limit(lungePh+angelPh);
        p.phase=t;
        return p;
    }

    // Snowball signature #3: Sewer-Scene "Look at me!" Silhouette-Breaking Point + Fierce Chomp-Shake (single click)
    // and Explosive Forward Lunge-Scream Hop (double click) with fluffy dust & soft sonic waves!
    public static void SnowballKarateSwat(ref Posture p,int paw,double t,double facing,double moving)
    {
        bool pair=paw==3;
        int sign=paw==2?-1:1;
        int hand=sign==1?0:1;
        double up=Fade(t,0,.20);
        double strike=Ease.Limit((t-.20)/.14);
        strike*=strike;
        double high=up*(1-strike);
        double impact=strike*(1-Fade(t,.58,.84));
        double flare=t<.30?0:Math.Pow(Ease.Limit(1-(t-.30)/.40),1.15);
        double active=Ease.Limit(high+impact);
        p.snowPsycho=Math.Max(p.snowPsycho,active);
        p.snowAngerFx=Math.Max(p.snowAngerFx,impact*.95);
        p.mouth=Math.Max(p.mouth,.90*active);
        p.spark=Math.Max(p.spark,active);
        p.earL+=.32*high+.48*impact;
        p.earR+=.44*high+.42*impact;
        p.spreadL+=.18*active;
        p.spreadR+=.26*active;
        p.scale*=1+.06*high-.055*Bump(t,.38,.08);
        if(pair)
        {
            // Explosive forward Lunge-Scream bunny hop (00:26.6 - 00:28.1) with shockwaves & landing dust!
            double air=Lift(Ease.Limit((t-.06)/.62));
            p.offset.y+=18.0*air;
            p.pitch+=.28*air+.12*impact;
            p.head+=new V(0,1.5*air,8.5*active);
            p.look+=new V(0,.16*active,0);
            p.fl=new V(19.5,16.5*air+12.5,17.5);
            p.fr=new V(-19.5,16.5*air+12.5,17.5);
            p.bl=new V(8.0,9.5*air,-12.0*air);
            p.br=new V(-8.0,9.5*air,-12.0*air);
            p.snowDust=Math.Max(p.snowDust,Math.Max(Bump(t,.10,.09)*.85,Bump(t,.70,.11)));
            p.slapL=p.slapR=flare;
        }
        else
        {
            // Snappy "Look at me!" arm raised horizontally OUTSIDE silhouette -> fierce lunge-chomp head shake (00:14.1 - 00:16.6)!
            double shake=S(t*28.0)*impact;
            p.pitch+=.18*impact;
            p.yaw+=sign*.22*high-sign*.18*impact+.10*shake;
            p.head+=new V(1.6*shake,-1.2*impact,6.5*impact);
            p.look+=new V(-sign*.12*active+.16*shake,.14*impact,sign*.12*active+.18*shake);
            V pointPose=new V(sign*23.0,26.0,16.5);
            V chompPose=new V(sign*21.0,22.5,19.5);
            V curPaw=V.Mix(p.Foot(hand),V.Mix(pointPose,chompPose,strike),active);
            p.Put(hand,curPaw);
            p.Put(1-hand,new V(-sign*8.5,14.5,13.5));
            if(hand==0)p.slapL=flare; else p.slapR=flare;
        }
    }

    // Snowball signature #4: Squished-cheek marshmallow sleep (from Secret Life of Pets 2 bed scene)!
    public static Posture SnowballSleep(double time)
    {
        Posture p=Posture.Stand();
        double t=Ease.Fraction(time/3.4),breath=.5-.5*C(t);
        p.hips=new V(0,10.0+1.1*breath,-4.0);
        p.chest=new V(0,13.0+1.3*breath,1.5);
        p.head=new V(0,21.0+.8*breath,5.0);
        p.look=new V(.12*S(t),.18+.03*breath,.08);
        p.fl=new V(6.5,2.0,14.0);
        p.fr=new V(-6.5,2.0,14.0);
        p.bl=new V(11.0,0,-4.0);
        p.br=new V(-11.0,0,-4.0);
        p.scale=1+.04*breath;
        p.earL=p.earR=.95+.08*breath;
        p.spreadL=p.spreadR=.72;
        p.open=0;
        p.snooze=1;
        p.snowNose=.25*S(t*2.0);
        return p;
    }

    // Snowball signature #5: Resists petting in Psycho Boss mode for 0.65s, then melts into blissful bunny!
    public static Posture SnowballPet(double time,double lean)
    {
        double melt=Ease.Ramp(time,.55,.85);
        Posture p=Posture.Stand();
        double sway=S(time*.7);
        double purr=S(time*4.5);
        double tilt=Ease.Bound(lean,-1,1);
        p.hips=new V(0,19.0,-4.0);
        p.chest=new V(1.2*tilt*melt,28.0+1.4*purr,1.5);
        p.head=new V(2.8*tilt*melt,47.5+1.8*melt+1.0*purr,3.5);
        p.look=new V(-.15*tilt*melt,-.22*melt+.08*(1-melt),.22*tilt*melt+.06*sway);
        p.fl=new V(5.6,9.5,14.0);
        p.fr=new V(-5.6,9.5,14.0);
        p.bl=new V(10.5,0,-2.0);
        p.br=new V(-10.5,0,-2.0);
        p.Ears(.25*melt+.15*(1-melt),.28*melt+.14*(1-melt));
        p.snowPsycho=1.0-melt;
        p.happy=.94*melt;
        p.open=Ease.Mix(1.0,.08,melt);
        p.hearts=.88*melt;
        p.smile=.95*melt;
        p.snowNose=S(time*14.0)*(1.0-melt*.5);
        p.phase=time*1.2;
        return p;
    }

    // Chloe signature: Slow, lazy, unbothered dismissive paw swat ("meh" energy!)
    public static void ChloeLazySwat(ref Posture p,int paw,double t,double facing,double moving)
    {
        bool pair=paw==3;
        int sign=paw==2?-1:1;
        int hand=sign==1?0:1;
        double slowT=Ease.Smooth(Ease.Limit(t*0.92));
        double up=Fade(slowT,0,.32);
        double down=Ease.Limit((slowT-.32)/.24);
        down*=down;
        double high=up*(1-down);
        double press=down*(1-Fade(slowT,.62,.86));
        double flare=t<.4?0:Math.Pow(Ease.Limit(1-(t-.4)/.34),1.25)*.70;
        p.slopExpr=Math.Max(p.slopExpr,.85*Ease.Limit(high+press));
        p.look+=new V(sign*.06*high,.08*press,sign*-.05*high);
        p.earL+=.12*press; p.earR+=.12*press;
        for(int i=0;i<2;i++)
        {
            if(i==hand||pair)
            {
                double side=i==0?1:-1;
                V start=p.Foot(i);
                V raise=new V(side*16.0,22.0,22.0);
                V tap=new V(side*7.0,2.0,32.0);
                V goal=V.Mix(tap,start,Fade(slowT,.60,.96));
                p.Put(i,V.Mix(V.Mix(start,raise,high),goal,down));
                if(i==0){p.curlFL=.35*high;p.slapL=flare;}else{p.curlFR=.35*high;p.slapR=flare;}
            }
        }
    }

    // Rakko signature: Crisp disciplined warrior paw-strike with proud steady stance & focused gaze!
    public static void RakkoWarriorSwat(ref Posture p,int paw,double t,double facing,double moving)
    {
        bool pair=paw==3;
        int sign=paw==2?-1:1;
        int hand=sign==1?0:1;
        double up=Fade(t,0,.20);
        double slash=Ease.Limit((t-.20)/.15);
        slash*=slash;
        double high=up*(1-slash);
        double impact=slash*(1-Fade(t,.56,.82));
        double active=Ease.Limit(high+impact);
        double flare=t<.33?0:Math.Pow(Ease.Limit(1-(t-.33)/.34),1.2);
        p.chibiExpr=Math.Max(p.chibiExpr,active);
        p.spark=Math.Max(p.spark,.90*active);
        p.yaw+=(pair?0:sign*.24*high-sign*.20*impact)*(1-.45*moving);
        p.look+=new V(pair?0:-sign*.12*active,-.04*high+.06*impact,pair?0:sign*.10*active);
        p.scale*=1+.04*high-.045*Bump(t,.38,.07);
        for(int i=0;i<2;i++)
        {
            if(i==hand||pair)
            {
                double side=i==0?1:-1;
                V start=p.Foot(i);
                V guardUp=new V(side*24.0,34.0,14.0);
                V cutFwd=new V(side*10.0,15.0,32.0);
                V goal=V.Mix(cutFwd,start,Fade(t,.54,.92));
                p.Put(i,V.Mix(V.Mix(start,guardUp,high),goal,slash));
                if(i==0){p.curlFL=.28*high;p.slapL=flare;}else{p.curlFR=.28*high;p.slapR=flare;}
            }
        }
    }

    // 1. Athletic tucked 360-degree backflip: coil crouch -> aerial tuck somersault -> cushioned touchdown.
    public static Posture Backflip(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double coil=Hold(t,0,.14,.19,.26);
        double u=Ease.Limit((t-.22)/.54);
        double loft=Math.Pow(Math.Max(0,4*u*(1-u)),.85);
        double tuck=Hold(t,.24,.34,.66,.75);
        double land=Bump(t,.80,.08);
        double reb=Bump(t,.91,.07);

        p.pivot=22;
        p.offset.y=46*loft;
        p.pitch=-Ease.Tau*Ease.Smooth(u);
        p.ground=1-Hold(t,.20,.28,.72,.80);

        V hipsBase=new V(0,28-8*coil-4.5*land+2*reb,-16.5-2*coil);
        V chestBase=new V(0,29.5-10*coil-6.5*land+3*reb,14-1.5*coil);
        V headBase=new V(0,53-13*coil-8*land+3.5*reb,23+2*coil);
        p.hips=V.Mix(hipsBase,new V(0,22,-10),tuck);
        p.chest=V.Mix(chestBase,new V(0,26,4),tuck);
        p.head=V.Mix(headBase,new V(0,34,15),tuck);
        p.look=new V(0,.18*coil+.36*tuck+.14*land-.08*reb,0);

        p.fl=V.Mix(p.fl,new V(8,8,9),tuck);
        p.fr=V.Mix(p.fr,new V(-8,8,9),tuck);
        p.bl=V.Mix(p.bl,new V(9,6,-6),tuck);
        p.br=V.Mix(p.br,new V(-9,6,-6),tuck);
        p.curlFL=p.curlFR=p.curlBL=p.curlBR=.92*tuck;

        p.Tail(L(.87,-.45,tuck),0,L(.83,-.75,tuck),0);
        p.Ears(.38*coil+.68*tuck+.22*land,.24*coil+.32*tuck);
        p.scale=1-.11*coil+.08*loft-.12*land+.055*reb;
        if(t>=.75&&t<=.89)
        {
            double puff=Fade(t,.75,.77)*Math.Pow(Ease.Limit(1-(t-.76)/.13),1.35)*.65;
            p.slapL=p.slapR=puff;
        }
        p.wind=1.15*loft;
        p.stars=Hold(t,.74,.80,.93,1);
        p.happy=.85*Hold(t,.78,.86,.94,1);
        p.spark=.95;
        p.blush=.55;
        p.phase=t*3;
        return p;
    }

    // 2. High-speed anime power-drift brake on sharp cursor reversal.
    public static Posture Drift(double t)
    {
        return Drift(t,1);
    }

    public static Posture Drift(double t,int turnSign)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double s=turnSign>=0?1.0:-1.0;
        double skid=Hold(t,.02,.14,.60,.82);
        double snap=Bump(t,.84,.11);

        p.pivot=14;
        p.roll=s*.42*skid-s*.08*snap;
        p.yaw=-s*.48*skid;
        p.pitch=-.12*skid;

        p.hips=new V(s*4.5*skid,28-8.5*skid,-16.5-2*skid);
        p.chest=new V(-s*2.5*skid,29.5-5.5*skid+2.5*snap,14+2.5*skid);
        p.head=new V(-s*3.5*skid,53-9*skid+3*snap,23+3.5*skid);
        p.look=new V(s*.55*skid,.06*skid,-s*.28*skid);

        p.fl=new V(10+5.5*skid,0,17+12.5*skid);
        p.fr=new V(-(10+5.5*skid),0,17+12.5*skid);
        p.bl=new V(10+6*skid,0,-17+7.5*skid);
        p.br=new V(-(10+6*skid),0,-17+7.5*skid);

        p.Ears(.72*skid,.58*skid);
        p.Tail(L(.873,.55,skid),-s*1.15*skid,L(.83,.35,skid),-s*.85*skid);
        p.ripple=.38*skid;
        p.wave=-Ease.Tau*t*3;

        double dust=Hold(t,.08,.18,.58,.74)*(.65+.35*Math.Abs(S(t*7)));
        p.slapL=p.slapR=.72*dust;
        p.scale=1-.065*skid+.045*snap;
        p.pupil=.9*skid;
        p.spark=.92*skid;
        p.wind=1.15*skid;
        return p;
    }

    // 3. Predator stealth stalk: low creeping steps -> 3-beat butt-wiggle -> forward pounce lunge.
    public static Posture Stalk(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double crouch=Hold(t,0,.14,.70,.78);
        double uC=Ease.Limit(t/.38);
        double sL=Bump(uC,.35,.24);
        double sR=Bump(uC,.78,.22);

        double wEnv=Hold(t,.36,.42,.68,.74);
        double wPh=(t-.38)/.34*3.0;
        double wig=S(wPh)*wEnv;

        double lu=Ease.Limit((t-.72)/.20);
        double arc=Lift(lu);
        double land=Bump(t,.93,.06);
        double lungeMix=Ease.Limit(arc+land);

        p.pivot=18;
        p.offset.z=16*Hold(t,.72,.84,.92,1);
        p.offset.y=22*arc;
        p.pitch=-.26*Bump(t,.76,.06)+.18*Bump(t,.88,.06);

        p.hips=new V(5.4*wig,28-9*crouch+4.5*wEnv-2.5*land,-16.5-3*crouch);
        p.hipTilt=.28*wig;
        p.chest=new V(-.8*wig,29.5-15.5*crouch-3.5*land,14+1.5*crouch);
        p.head=new V(0,53-19*crouch-4*land,23+5*crouch);
        p.look=new V(0,.14*crouch-.16*arc+.12*land,.08*wig);

        p.fl=new V(L(10,9,lungeMix),4.5*sL+16.0*arc,17+5*sL+20*lungeMix);
        p.fr=new V(L(-10,-9,lungeMix),4.5*sR+16.0*arc,17+5*sR+20*lungeMix);
        p.curlFL=p.curlFR=.22*arc;

        p.Tail(L(.873,.22,crouch),-.35*wig,L(.83,.25,crouch),.55*S(wPh*2)*crouch);
        p.tiltTip=.85*wEnv*S(wPh*3);

        if(t>=.88&&t<=.99)
        {
            p.slapL=p.slapR=.65*Bump(t,.93,.05);
        }
        p.Ears(.52*crouch+.22*land,.38*crouch+.15*land);
        p.scale=1-.06*crouch+.07*arc-.08*land;
        p.pupil=crouch;
        p.spark=.95;
        p.blush=.42*Ease.Limit(crouch+arc);
        return p;
    }

    // 4. Playful 3-revolution C-curved tail chase ending in a brief dizzy head-shake.
    public static Posture ChaseTail(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double u=Ease.Limit((t-.06)/.74);
        double turns=u<.72
            ?2.15*Math.Pow(Math.Max(0,u/.72),1.55)
            :2.15+.85*(1-Math.Pow(Math.Max(0,(1-u)/.28),1.6));
        double spin=Hold(t,.06,.16,.72,.82);

        p.yaw=Ease.Tau*turns;
        p.offset=new V(Math.Sin(p.yaw)*4*spin,0,Math.Cos(p.yaw)*4*spin);
        p.roll=-.14*spin;

        p.hips=new V(-4.2*spin,28,-13*spin-16.5*(1-spin));
        p.chest=new V(3.8*spin,29.5,11.5*spin+14*(1-spin));
        p.head=new V(9.5*spin,53,16.5*spin+23*(1-spin));
        p.look=new V(.72*spin,.22*spin,.22*spin);

        p.Tail(L(.873,.55,spin),1.38*spin,L(.83,.65,spin),1.45*spin);
        p.ripple=.28*spin;
        p.wave=Ease.Tau*turns*2;
        Prance(ref p,turns*2.4,spin);

        double diz=Hold(t,.76,.82,.94,1);
        double shk=Hold(t,.84,.88,.95,.99)*S(t*20);
        p.dizzy=.55*Hold(t,.74,.80,.89,.95);
        p.stars=.72*Hold(t,.76,.82,.93,.98);
        p.phase=t*4;
        p.look.x+=.28*shk;
        p.look.z+=.32*shk+.14*diz*S(t*6);
        p.earL+=.36*shk;
        p.earR-=.36*shk;
        p.spreadL+=Math.Abs(shk)*.25;
        p.spreadR+=Math.Abs(shk)*.25;
        p.spark=.85*spin;
        p.blush=.45*Ease.Limit(spin+diz);
        return p;
    }

    // 5. Friendly bipedal stand-and-wave greeting with right paw raised high.
    public static Posture WaveHello(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double up=Hold(t,0,.18,.82,1);
        double wEnv=Hold(t,.16,.24,.76,.86);
        double wv=S((t-.20)*5.2)*wEnv;

        p.hips=new V(0,L(28,15.5,up),L(-16.5,-5,up));
        p.chest=new V(1.6*up-1.2*wv,L(29.5,38.5,up)+Math.Abs(wv),L(14,3,up));
        p.head=new V(2.2*up-1.5*wv,L(53,66,up)+1.2*Math.Abs(wv),L(23,10.5,up));
        p.chestTilt=-.14*up+.09*wv;
        p.look=new V(-.10*up,-.10*up,.16*up+.12*wv);

        p.bl=V.Mix(p.bl,new V(14.5,0,5.5),up);
        p.br=V.Mix(p.br,new V(-14.5,0,5.5),up);
        p.fl=V.Mix(p.fl,new V(9.5,22,14.5),up);
        p.curlFL=.55*up;
        p.fr=V.Mix(p.fr,new V(-19-9.5*wv,52+4*C((t-.20)*5.2)*wEnv,17.5),up);
        p.curlFR=(.18+.14*Math.Abs(wv))*up;

        p.Tail(L(.873,.22,up),1.85*up+.25*wv,L(.83,.45,up),-1.35*up+.30*wv);
        p.Ears(-.08*up,.16*up);
        p.happy=.92*up;
        p.open=1-.85*up;
        p.blush=.85*up;
        p.smile=.95*up;
        p.spark=.90*up;
        p.scale=1+.03*up;
        return p;
    }

    // 6. Double wind-up inhale -> explosive backward-recoil sneeze -> crisp head shake & blink.
    public static Posture Sneeze(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double in1=Bump(t,.16,.13);
        double in2=Bump(t,.39,.15);
        double inh=Ease.Limit(in1*.65+in2*1.15);

        p.chest+=new V(0,4.5,-2.5)*inh;
        p.head+=new V(0,7.5,-4.5)*inh;
        p.look.y=-.52*inh;
        p.scale=1+.065*inh;
        p.open=1-.72*inh;
        p.mouth=.45*in2;

        double burst=Hold(t,.47,.51,.60,.74);
        double snap=Bump(t,.52,.055);
        p.offset.z=-14.5*Hold(t,.49,.54,.66,.82);
        p.offset.y=8.5*Bump(t,.53,.065);
        p.pivot=18;
        p.pitch=.34*snap-.16*Bump(t,.62,.08);
        p.chest+=new V(0,-8.5,4.5)*snap;
        p.head+=new V(0,-14.5,9.5)*snap;
        p.look.y+=.68*snap;
        p.open=Math.Min(p.open,1-.96*burst);
        p.happy=.75*burst;
        p.mouth=Math.Max(p.mouth,.92*snap);
        p.Ears(-.18*inh*(1-burst)+.82*burst,.46*inh*(1-burst)+.55*burst);
        p.Tail(.873+.38*inh-.45*burst,0,.83+.25*inh-.40*burst,-.30*snap);
        p.scale*=1-.11*snap;
        p.slapL=p.slapR=.60*snap;
        p.blush=.68*Hold(t,.50,.58,.86,.98);

        double shk=Hold(t,.72,.77,.89,.95)*S(t*22);
        p.look.x+=.28*shk;
        p.look.z+=.32*shk;
        p.earL+=.38*shk;
        p.earR-=.38*shk;
        p.spreadL+=Math.Abs(shk)*.25;
        p.spreadR+=Math.Abs(shk)*.25;
        p.open=Ease.Limit(Math.Min(p.open,1-.92*Bump(t,.94,.035)));
        return p;
    }

    // 7. Deep feline U-bow stretch & big yawn followed by a travelling head-to-tail shake-off.
    public static Posture BigYawn(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double bow=Hold(t,.04,.22,.48,.64);
        double yawn=Hold(t,.18,.28,.44,.56);

        p.hips=new V(0,28+11.5*bow,-16.5-5.5*bow);
        p.chest=new V(0,29.5-15.5*bow,14+2.5*bow);
        p.head=new V(0,53-20.5*bow,23+6.5*bow);
        p.look=new V(0,-.38*bow-.18*yawn,.05*S(t*4)*bow);

        p.fl=new V(L(10,8.5,bow),0,17+22.5*bow);
        p.fr=new V(L(-10,-8.5,bow),0,17+22.5*bow);
        p.bl=new V(L(10,10.5,bow),0,-17-4.5*bow);
        p.br=new V(L(-10,-10.5,bow),0,-17-4.5*bow);

        p.mouth=.98*yawn;
        p.happy=.72*yawn;
        p.open=1-.90*yawn;
        p.blush=.55*bow;
        p.scale=1+.055*bow;
        p.Tail(L(.87,1.55,bow),0,L(.83,.28,bow),.35*S(t*3)*bow);

        const double f=14.5;
        double wH=Hold(t,.60,.65,.78,.84)*S(t*f);
        double wC=Hold(t,.65,.70,.83,.89)*S(t*f-.22);
        double wP=Hold(t,.70,.75,.88,.94)*S(t*f-.44);
        double wT=Hold(t,.74,.79,.92,.98)*S(t*f-.66);
        p.look.z+=.44*wH;
        p.look.x+=.22*wH;
        p.earL+=.45*wH;
        p.earR-=.45*wH;
        p.spreadL+=Math.Abs(wH)*.28;
        p.spreadR+=Math.Abs(wH)*.28;
        p.chestTilt+=.34*wC;
        p.chest.x+=2.6*wC;
        p.hipTilt+=.32*wP;
        p.hips.x+=2.4*wP;
        p.tailSide+=.85*wT;
        p.hook+=.95*wT;
        p.tiltTip+=.75*wT;
        p.open=Math.Min(p.open,1-.82*Hold(t,.62,.67,.82,.88));
        return p;
    }

    // 8. Playful roll-onto-back belly flop with curled wiggling paws (roll strictly <= 0.96*PI).
    public static Posture BellyFlop(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double inv=Hold(t,.07,.24,.76,.92);
        double wEnv=Hold(t,.22,.30,.72,.80);

        p.pivot=22;
        p.roll=Math.Min(Math.PI*.96,Math.PI*.91*inv+.14*wEnv*S(t*3.8));
        p.offset.y=3.5*inv;
        p.ground=1-.75*inv;

        p.hips=new V(0,L(28,29.5,inv),L(-16.5,-14.5,inv));
        p.chest=new V(0,L(29.5,30.5,inv),L(14,12.5,inv));
        p.head=new V(0,L(53,35,inv),L(23,25,inv));
        p.look=new V(.22*wEnv*S(t*2.6),-.36*inv,.14*wEnv*C(t*2.6));

        double wf=S(t*9.5)*wEnv;
        double wb=C(t*8.5)*wEnv;
        p.fl=V.Mix(p.fl,new V(10.5,4+3.2*wf,13.5+3*wf),inv);
        p.fr=V.Mix(p.fr,new V(-10.5,4-3.2*wf,13.5-3*wf),inv);
        p.bl=V.Mix(p.bl,new V(10,4.5+3.5*wb,-13+3.5*wb),inv);
        p.br=V.Mix(p.br,new V(-10,4.5-3.5*wb,-13-3.5*wb),inv);
        p.curlFL=p.curlFR=p.curlBL=p.curlBR=.88*inv;

        p.Tail(L(.87,.18,inv),.45*wEnv*S(t*5.2),L(.83,.35,inv),.65*wEnv*C(t*5.2));
        p.Ears(.28*inv,.32*inv);
        p.happy=.94*inv;
        p.open=1-.88*inv;
        p.blush=.88*inv;
        p.smile=.95*inv;
        p.hearts=.90*Hold(t,.24,.34,.74,.86);
        p.phase=t*2.2;
        p.scale=1-.05*Bump(t,.93,.06);
        return p;
    }

    // 9. Joyous rhythmic celebration dance with alternating cheer paws, kicks, hearts and stars.
    public static Posture VictoryDance(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double act=Hold(t,0,.12,.88,1);
        double bt=(t-.08)*4.5;
        double bnc=Math.Abs(S(bt))*act;
        double sd=S(bt*.5)*act;
        double kL=Math.Max(0,sd);
        double kR=Math.Max(0,-sd);

        p.offset.y=14*bnc;
        p.yaw=.22*sd;
        p.roll=-.10*sd;

        p.hips=new V(-2.4*sd,L(28,18,act)+2*bnc,L(-16.5,-5,act));
        p.chest=new V(2.4*sd,L(29.5,37.5,act)+3*bnc,L(14,3.5,act));
        p.head=new V(2.8*sd,L(53,64.5,act)+3.5*bnc,L(23,10.5,act));
        p.hipTilt=.16*sd;
        p.chestTilt=-.18*sd;
        p.look=new V(-.18*sd,-.16*act-.08*bnc,.22*sd);

        p.fl=V.Mix(p.fl,new V(18+4*kL,44+13*kL+4*bnc,18),act);
        p.fr=V.Mix(p.fr,new V(-18-4*kR,44+13*kR+4*bnc,18),act);
        p.curlFL=p.curlFR=.25*act;
        p.bl=V.Mix(p.bl,new V(13.5+5.5*kR,11*kR,4+10*kR),act);
        p.br=V.Mix(p.br,new V(-13.5-5.5*kL,11*kL,4+10*kL),act);

        p.Tail(L(.873,1.15,act),.55*sd,L(.83,.45,act),.65*C(bt)*act);
        p.Ears(-.10*bnc,.22*act);
        p.scale=1+.065*bnc-.045*(1-bnc)*act;
        p.happy=.92*act;
        p.open=1-.82*act;
        p.mouth=.45*bnc;
        p.blush=.85*act;
        p.smile=.96*act;
        p.spark=act;
        p.stars=.92*Hold(t,.10,.20,.84,.96);
        p.hearts=.88*Hold(t,.16,.28,.80,.94);
        p.phase=t*3.2;
        return p;
    }

    // 10. Curious ledge peek: front paws hooked forward while scanning side-to-side below.
    public static Posture EdgePeek(double t)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        double pk=Hold(t,0,.20,.80,1);
        double sc=Hold(t,.22,.30,.72,.82)*S((t-.22)*1.65);

        p.pivot=14;
        p.pitch=.14*pk;
        p.hips=new V(-1.2*sc,L(28,22,pk),L(-16.5,-19.5,pk));
        p.chest=new V(1.5*sc,L(29.5,17.5,pk),L(14,19.5,pk));
        p.head=new V(3*sc,L(53,33.5,pk)-2*Math.Abs(sc),L(23,32.5,pk));
        p.look=new V(.42*sc,.24*pk,.16*sc);
        p.gazeX=.65*sc;
        p.gazeY=.55*pk;

        p.fl=V.Mix(p.fl,new V(11.5,10.5,34),pk);
        p.fr=V.Mix(p.fr,new V(-11.5,10.5,34),pk);
        p.curlFL=p.curlFR=.58*pk;
        p.bl=V.Mix(p.bl,new V(10,0,-21),pk);
        p.br=V.Mix(p.br,new V(-10,0,-21),pk);

        p.Ears(-.22*pk,.24*pk);
        p.Tail(L(.873,.48,pk),-.35*sc,L(.83,.65,pk),.45*S(t*5)*pk);
        p.tiltTip=.55*pk*S(t*8);
        p.spark=.96*pk;
        p.pupil=.85*pk;
        p.blush=.40*pk;
        p.open=Math.Max(0,L(1.0,1.06,pk)-.9*Bump(t,.52,.035));
        return p;
    }

    // 11. Seated Bongo-Cat desk drumming (continuous demo when tapSide==0, live keystroke tap otherwise).
    public static Posture BongoPaws(double time,int tapSide)
    {
        Posture p=Posture.Stand();
        double downL,downR,readyL,readyR;
        if(tapSide==0)
        {
            double c=S(time*3.8);
            downL=Math.Max(0,c);
            downR=Math.Max(0,-c);
            readyL=downR;
            readyR=downL;
        }
        else
        {
            double u=Ease.Limit(time/.16);
            double hit=Math.Max(0,Math.Sin(Math.PI*Ease.Limit(u/.55)));
            downL=tapSide>0?hit:0;
            downR=tapSide<0?hit:0;
            readyL=tapSide<0?(.45+.55*hit):(1-hit)*.55;
            readyR=tapSide>0?(.45+.55*hit):(1-hit)*.55;
        }

        p.hips=new V(0,15.5,-7.5);
        p.chest=new V((downL-downR)*1.8,31.5-2.4*(downL+downR),5.5);
        p.head=new V((downL-downR)*2.2,58.5-2.8*(downL+downR),15.5);
        p.chestTilt=.13*(downL-downR);
        p.look=new V(.08*(downL-downR),.14+.08*(downL+downR),.10*(downL-downR));
        p.bl=new V(15.5,0,7.5);
        p.br=new V(-15.5,0,7.5);

        p.fl=new V(11.5-2*downL,17.5+9.5*readyL-15.5*downL,25.5+8.5*downL);
        p.fr=new V(-11.5+2*downR,17.5+9.5*readyR-15.5*downR,25.5+8.5*downR);
        p.curlFL=.25+.35*readyL;
        p.curlFR=.25+.35*readyR;
        p.slapL=.58*downL;
        p.slapR=.58*downR;

        p.Tail(.20,2.20+.22*(downL-downR),.35,-1.85);
        p.Ears(.12*(downL+downR),.16);
        p.spark=.88;
        p.smile=.88;
        p.blush=.58;
        p.happy=.22*(downL+downR);
        return p;
    }

    // 12. Group-specific signature showcase: Superhero hover, Chiikawa cheer hops, SLOP play-bow, Classic cat swat-rear.
    public static Posture HeroHover(double t,int coat)
    {
        t=Ease.Limit(t);
        Posture p=Posture.Stand();
        switch(Characters.GroupOf(coat))
        {
            case 3: // Superheroes (24..29)
            {
                double tk=Hold(t,0,.20,.82,1);
                double cr=Bump(t,.06,.06);
                double hv=Hold(t,.14,.28,.76,.88);
                double bob=S(t*2.2)*hv;

                p.offset.y=Ease.Bound(30*tk+4*bob,0,34);
                p.pivot=20;
                p.pitch=-.18*tk;
                p.hips=new V(0,L(28,22,tk),L(-16.5,-12,tk));
                p.chest=new V(0,L(29.5,36,tk)+1.5*bob,L(14,11,tk));
                p.head=new V(0,L(53,62,tk)+1.8*bob,L(23,18,tk));
                p.look=new V(.12*S(t*1.4)*hv,-.26*tk,.06*bob);

                p.fr=V.Mix(p.fr,new V(-14,50+3*bob,22),tk);
                p.fl=V.Mix(p.fl,new V(12.5,22,14),tk);
                p.bl=V.Mix(p.bl,new V(9.5,4,-24),tk);
                p.br=V.Mix(p.br,new V(-9.5,8,-20),tk);
                p.curlBL=p.curlBR=.30*tk;

                p.wind=1.42*tk;
                p.ground=1-tk;
                p.Tail(L(.873,.45,tk),.25*S(t*3)*tk,L(.83,.30,tk),.45*C(t*3)*tk);
                p.ripple=.42*tk;
                p.wave=-Ease.Tau*t*3;
                p.Ears(.25*tk,.18*tk);
                p.stars=.85*hv;
                p.spark=1;
                p.phase=t*3;
                p.scale=1-.06*cr+.04*tk;
                return p;
            }
            case 1: // Chiikawa (8..15, incl. Usagi)
            {
                double env=Hold(t,.02,.08,.92,.98);
                double uH=Ease.Fraction(t*3);
                double hop=Lift(uH)*env;
                double sq=(Bump(uH,.95,.10)+Bump(uH,.05,.08))*env;
                double w=S(t*9);

                p.offset.y=24*hop;
                p.scale=1+.08*hop-.09*sq;
                p.chest.y+=2.5*hop;
                p.head.y+=3.5*hop;
                p.look=new V(.10*w*env,-.16*hop,.14*w*env);

                p.fl=V.Mix(p.fl,new V(23+3*w,46+9*hop,14),env);
                p.fr=V.Mix(p.fr,new V(-23+3*w,46+9*hop,14),env);

                double joy=Hold(t,.05,.15,.86,.96);
                p.happy=.94*joy;
                p.open=1-.82*joy;
                p.mouth=.72*hop;
                p.blush=.92*env;
                p.smile=.95*env;
                p.spark=.95*env;
                p.hearts=.85*Hold(t,.08,.18,.84,.94);
                p.stars=.85*Hold(t,.08,.18,.84,.94);
                p.phase=t*3;
                if(coat==Characters.Usagi)
                {
                    p.earL=.25*w*env;
                    p.earR=-.25*w*env;
                    p.chibiYaha=env;
                }
                return p;
            }
            case 2: // The Secret Life of Pets (16..23, incl. Snowball)
            {
                double env=Hold(t,.02,.10,.92,.99);
                double bow=Hold(t,.04,.16,.42,.54);
                double hops=Math.Max(Lift(Ease.Limit((t-.50)/.20)),Lift(Ease.Limit((t-.72)/.20)));

                p.offset.y=18*hops;
                p.hips=new V(2*S(t*7)*bow,28+6.5*bow,-16.5-2.5*bow);
                p.chest=new V(0,29.5-11*bow+5*hops,14+3.5*bow);
                p.head=new V(0,53-10.5*bow+6*hops,23+4.5*bow);
                p.look=new V(.10*S(t*7)*bow,-.18*bow-.14*hops,.08*S(t*7)*bow);

                p.fl=new V(L(10,11,env),18*hops,17+12*bow+6*hops);
                p.fr=new V(L(-10,-11,env),18*hops,17+12*bow+6*hops);
                p.slapL=p.slapR=.48*Math.Max(Bump(t,.70,.035),Bump(t,.92,.035));

                p.Tail(L(.873,1.30,env),.72*S(t*10)*env,L(.83,.52,env),.65*C(t*10)*env);
                p.Ears(.18*bow-.14*hops,.22*env);
                p.scale=1-.04*bow+.06*hops;
                p.slopPant=.82*env;
                p.slopWiggle=.75*bow;
                p.spark=.92*env;
                p.blush=.55*env;
                p.smile=.90*env;
                p.stars=.85*Hold(t,.46,.56,.88,.97);
                p.phase=t*3;
                if(coat==Characters.Snowball)
                {
                    // Snowball movie signature: furious Boss Lunge-Scream -> split-second angelic "Follow me!" hop with sparkles!
                    double rage=Hold(t,.06,.14,.44,.50);
                    double angel=Hold(t,.50,.56,.92,.99);
                    p.offset.y=12.0*hops;
                    p.pitch=.24*rage;
                    p.look=new V(.10*S(t*7)*bow,.14*rage-.06*angel,-.14*angel);
                    p.snowPsycho=rage;
                    p.snowAngerFx=rage;
                    p.snowManic=angel;
                    p.snowSparkle=angel;
                    p.snowDust=Math.Max(Bump(t,.70,.05),Bump(t,.92,.05));
                    p.snowCarrot=Hold(t,.54,.62,.88,.96);
                    p.mouth=Math.Max(p.mouth,Math.Max(.88*rage,.85*angel));
                    p.stars=0; // Never put a yellow star on Snowball's forehead!
                    p.blush=0;
                }
                return p;
            }
            case 4: // Wild (30..35: RedFox, RedPanda, CoralCrab, GoldenDog, Capybara, Penguin)
            {
                double env=Hold(t,.02,.10,.90,.99);
                double uH=Ease.Fraction(t*2.5);
                double hop=Lift(uH)*env;
                double w=S(t*6.5)*env;
                double cheerL=Math.Max(0,S(t*5.5))*env;
                double cheerR=Math.Max(0,-S(t*5.5))*env;
                bool isCapy=coat==Characters.Capybara;
                bool isCrab=coat==Characters.CoralCrab;
                bool isPeng=coat==Characters.Penguin;

                p.offset.y=(isCapy?12.0:isPeng?22.0:24.0)*hop;
                p.yaw=isCrab?.22*w:.16*w;
                p.roll=isCrab?-.10*w:isPeng?-.12*w:-.06*w;
                p.hips=new V(-1.6*w,L(28,isCapy?26:20,env)+2.0*hop,L(-16.5,-8.0,env));
                p.chest=new V(1.6*w,L(29.5,isCapy?32:36,env)+2.5*hop,L(14,7.0,env));
                p.head=new V(1.8*w,L(53,isCapy?54:59,env)+2.5*hop,L(23,14.5,env));
                p.chestTilt=-.12*w;
                p.look=new V(.14*w,-.12*env-.08*hop,.12*w);

                // Raise claws / flippers / paws decisively (>= 16) for dynamic Wild showcase!
                double liftBase=isCapy?22.0:30.0;
                double liftAmp=isCapy?10.0:16.0;
                p.fl=V.Mix(p.fl,new V(18.0+6.0*cheerL,liftBase+liftAmp*cheerL+4.0*hop,18.0+6.0*cheerL),env);
                p.fr=V.Mix(p.fr,new V(-18.0-6.0*cheerR,liftBase+liftAmp*cheerR+4.0*hop,18.0+6.0*cheerR),env);
                p.curlFL=.22*env;
                p.curlFR=.22*env;
                p.bl=V.Mix(p.bl,new V(12.0,isCapy?2.0*hop:5.0*hop,-10.0),env);
                p.br=V.Mix(p.br,new V(-12.0,isCapy?2.0*hop:5.0*hop,-10.0),env);

                // Rhythmic pincer snip / flipper clap accents
                if(isCrab||isPeng)
                {
                    p.slapL=.62*cheerL;
                    p.slapR=.62*cheerR;
                }
                else
                {
                    p.slapL=.40*Math.Max(0,Bump(uH,.48,.12))*env;
                    p.slapR=.40*Math.Max(0,Bump(uH,.52,.12))*env;
                }

                p.Tail(L(.873,1.26,env),.85*w,L(.83,.46,env),.78*C(t*6.5)*env);
                p.ripple=.36*env;
                p.wave=Ease.Tau*t*3.2;
                p.Ears(isCapy?.10*env:(-.08*hop+.14*Math.Abs(w)),.22*env);
                p.scale=1+(isCapy?.04:.065)*hop-.045*(1-hop)*env;
                p.happy=(isCapy?.92:.78)*env;
                p.open=isCapy?(.18+.12*hop):(1-.62*env);
                p.mouth=(isPeng?.75:isCapy?.22:.50)*hop;
                p.blush=.72*env;
                p.smile=.94*env;
                p.spark=.96*env;
                p.stars=.88*Hold(t,.12,.22,.84,.96);
                if(isCapy)p.hearts=.85*Hold(t,.18,.28,.82,.94);
                p.phase=t*3.0;
                return p;
            }
            default: // Group 0: Classic Cats (0..7)
            {
                double rear=Hold(t,.04,.22,.74,.92);
                double sw1=Bump(t,.42,.10);
                double sw2=Bump(t,.62,.10);

                p.hips=new V(0,L(28,16.5,rear),L(-16.5,-5.5,rear));
                p.chest=new V(2*(sw1-sw2),L(29.5,42,rear),L(14,2,rear));
                p.head=new V(2.5*(sw1-sw2),L(53,69,rear),L(23,9.5,rear));
                p.chestTilt=.14*(sw1-sw2);
                p.look=new V(-.12*(sw1-sw2),-.16*rear,.12*(sw1-sw2));

                p.bl=V.Mix(p.bl,new V(14,0,5),rear);
                p.br=V.Mix(p.br,new V(-14,0,5),rear);
                p.fl=V.Mix(p.fl,new V(14+10*sw1,46+12*sw1,20+8*sw1),rear);
                p.fr=V.Mix(p.fr,new V(-14-10*sw2,46+12*sw2,20+8*sw2),rear);
                p.curlFL=(.24+.32*sw1)*rear;
                p.curlFR=(.24+.32*sw2)*rear;
                p.slapL=.65*sw1;
                p.slapR=.65*sw2;

                p.Tail(L(.873,.35,rear),1.65*rear+.28*(sw1-sw2),L(.83,.52,rear),-1.25*rear);
                p.Ears(.14*(sw1+sw2),.18*rear);
                p.scale=1+.045*rear;
                p.stars=.80*Hold(t,.32,.42,.76,.88);
                p.spark=.96*rear;
                p.blush=.62*rear;
                p.smile=.88*rear;
                p.happy=.45*rear;
                p.phase=t*3;
                return p;
            }
        }
    }
}
