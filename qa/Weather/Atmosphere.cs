partial class Sphere {
  KrakenMare.Front weather;
  record struct Vector2(float x,float y) {
    public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
    public static Vector2 operator *(Vector2 a,float b)=>new(a.x*b,a.y*b);
  }
  record struct Color32(byte r,byte g,byte b,byte a);
  class Mesh {public Color[] colors;}
  readonly Mesh sky=new(),cirrus=new(),banks=new();
  const int Dome=SkyStride*(SkyRows+1), Deck=Dome-DeckStart;
  readonly Vector3[] skyDirections=new Vector3[Dome];
  readonly Color[] skyTint=new Color[Dome],upperTint=new Color[Deck],lowerTint=new Color[Deck];
  readonly float[] maskWeight=new float[MaskSide*MaskSide];
  readonly Color32[] transmission=new Color32[MaskSide*MaskSide];
  readonly Color zenith=new(.3f,.1f,.07f),horizon=new(.8f,.5f,.3f),glint=new(1,.7f,.58f),Scarlet=new(1,.084f,.034f);
  Vector3 sun;
  float mist,day,air,burst,charge,lastBurst,lastCharge,lastDust,lastSnow,snow,dust;
  float CloudGlow(Vector3 p)=>burst*(1+p.y)*.5f;

  void CheckAtmosphere(){
    for(int j=0,k=0;j<=SkyRows;j++){
      float angle=j<HorizonRow?.5f*MathF.PI*(j-HorizonRow)/HorizonRow:
        .5f*MathF.PI*MathF.Pow((j-HorizonRow)/(float)(SkyRows-HorizonRow),1.22f);
      float y=MathF.Sin(angle),r=MathF.Cos(angle);
      if(j<=HorizonRow && DeckFade(y)!=0)throw new Exception("removed cloud geometry has opacity");
      for(int i=0;i<=SkyColumns;i++,k++){
        float az=i*(2f*MathF.PI/SkyColumns);
        skyDirections[k]=new(MathF.Sin(az)*r,y,MathF.Cos(az)*r);
      }
    }
    for(int t=0;t<16;t++){
      sun=new Vector3(MathF.Cos(t),MathF.Sin(t),MathF.Sin(.12f*t)).normalized;
      day=Smooth(-.235f,.225f,sun.y);air=1-.02f*t;mist=t*.0625f;burst=t%2==0?0:.5f;charge=burst;
      ShadeSky(air);
      float dusk=Smooth(-.23f,-.02f,sun.y)*(1f-Smooth(.025f,.31f,sun.y));
      float aureole=Smooth(-.20f,.10f,sun.y)*(1f-.76f*mist);
      Color light=glint*(.34f*aureole);
      for(int k=0;k<Dome;k++){
        var d=skyDirections[k];
        float falloff=1f/(1f+(1f-Vector3.Dot(sun,d))*9.3f);
        Color gradient=Color.Lerp(horizon,zenith,Smooth(-.022f,.94f,MathF.Sqrt(MathF.Max(0,d.y))));
        gradient+=light*(falloff*(.42f+.58f*falloff));
        gradient+=new Color(.23f,.084f,.004f)*(dusk*falloff);
        if(burst>0)gradient+=Scarlet*(.59f*CloudGlow(d));
        if(sky.colors[k]!=Tint(gradient,air))throw new Exception("dome mismatch");
        if(k<DeckStart)continue;
        CheckDeck(true,k,d);CheckDeck(false,k,d);
      }
    }
    Console.WriteLine($"PASS {16*(Dome+2*Deck)} sky and cloud colours against original calculations. {4*HorizonRow*SkyColumns} transparent triangles removed.");
    CheckDarkness();CheckMask();CheckCadence();
  }

  void CheckDarkness(){
    double first=KrakenMare.Front.LongNight.StartDay(7,1)*1200d;
    weather=new KrakenMare.Front(300,7,false,0,1200,first+200);
    if(weather.Night.Depth!=1)throw new Exception("night fixture");
    day=burst=charge=0;mist=weather.Haze;air=1;
    sun=new Vector3(1,0,0);
    ShadeSky(1);
    for(int i=0;i<Dome;i++){
      float y=skyDirections[i].y;
      var gradient=Color.Lerp(horizon,zenith,Smooth(-.022f,.94f,MathF.Sqrt(MathF.Max(0,y))));
      if(sky.colors[i]!=Tint(gradient,1))throw new Exception("solar halo during Long Night");
    }
    weather=default;
    Console.WriteLine("PASS no residual sunlight on Long Night sky.");
  }

  void CheckDeck(bool upper,int i,Vector3 d){
    Color tone=Color.Lerp(zenith,horizon,upper?.93f:.83f);
    if(upper)tone=Color.Lerp(tone,new Color(.98f,.87f,.72f),day*(1f-mist)*.69f);
    else tone=Color.Lerp(tone,new Color(1f,.838f,.651f),day*(1f-.91f*mist)*.67f*(1f-charge));
    float g=MathF.Max(0,Vector3.Dot(sun,d));g*=g;
    Color c=tone+glint*(.35f*day*g*g*(upper?1f:.54f));
    if(burst>0)c+=Scarlet*((upper?.65f:.91f)*CloudGlow(d));
    if((upper?cirrus:banks).colors[i-DeckStart]!=Tint(c,air*DeckOpacity(upper)*DeckFade(d.y)))
      throw new Exception("deck mismatch");
  }

  void CheckMask(){
    PrepareMask();
    int active=0;
    foreach(float w in maskWeight)if(w>0)active++;
    float worst=0;
    foreach(bool upper in new[]{false,true})
    foreach(float h in new[]{.041f,.11f,.5f,.9f,1f}){
      sun=new Vector3(MathF.Sqrt(1-h*h),h,0);
      var right=new Vector3(h*.8f,-sun.x*.8f,.6f);
      var step=DeckStep(upper,right);
      for(int j=0;j<MaskSide;j++){
        var row=new Vector3(10f,.3f,-20f)+new Vector3(.6f*h,-.6f*sun.x,-.8f)*(((j+.5f)/MaskSide-.5f)*Span);
        var origin=ProjectToDeck(upper,row);
        for(int i=0;i<MaskSide;i++){
          float x=((i+.5f)/MaskSide-.5f)*Span;
          var value=origin+step*x;
          var reference=ProjectToDeck(upper,row+right*x);
          worst=MathF.Max(worst,CloudMapSize*MathF.Max(MathF.Abs(value.x-reference.x),MathF.Abs(value.y-reference.y)));
        }
      }
    }
    if(worst>.002f || active>=maskWeight.Length*.8f)throw new Exception("cloud projection");
    Console.WriteLine($"PASS shadow projection error <= {worst:F6} texels. {active} of {maskWeight.Length} mask pixels sampled.");
  }

  void CheckCadence(){
    LightingSample sample=default;
    int hits=0;
    const int frames=120;
    for(int j=0;j<frames;j++){
      float angle=2f*MathF.PI*j/(1200*frames);
      sun=new Vector3(MathF.Sin(angle),MathF.Cos(angle),0);
      if(sample.Refresh(j/(double)frames,sun,1,1,.12f,false))hits++;
    }
    if(hits is <10 or >12 || sample.Refresh(119d/120,sun,1,1,.12f,false) ||
       !sample.Refresh(1,sun,1,1,.12f,true) || !sample.Refresh(1,sun,1,.95f,.12f,false) ||
       !sample.Refresh(1,sun,1,.95f,.30f,false) || !sample.Refresh(0,sun,1,.95f,.30f,false))
       throw new Exception("sky lighting invalidation");
    int old=frames*Dome*3,after=hits*(Dome+2*Deck);
    Console.WriteLine($"PASS {hits} dome/sky colour updates in 120 simulated clear frames. {old} -> {after} colours. Lightning, altitude, haze and clock rewind bypass reuse.");
  }
}
