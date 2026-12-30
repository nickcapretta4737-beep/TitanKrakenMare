partial class Sphere {
  record struct Vector3(float x,float y,float z) {
    public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    public float sqrMagnitude=>Dot(this,this);
    public static float Dot(Vector3 p,Vector3 q)=>p.x*q.x+p.y*q.y+p.z*q.z;
    public Vector3 normalized{get{float r=MathF.Sqrt(Dot(this,this));return new(x/r,y/r,z/r);}}
  }
  record struct Color(float x,float y,float z,float alpha=1) {
    public static Color operator +(Color a,Color b)=>new(a.x+b.x,a.y+b.y,a.z+b.z,a.alpha+b.alpha);
    public static Color operator *(Color a,float k)=>new(a.x*k,a.y*k,a.z*k,a.alpha*k);
    public static Color Lerp(Color a,Color b,float t)=>new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);
  }
  static Color Tint(Color c,float opacity)=>new(c.x,c.y,c.z,opacity);
  static class Mathf {
    public const float PI=MathF.PI;
    public static int Trig;
    public static float Sin(float x){Trig++; return MathF.Sin(x);}
    public static float Cos(float x){Trig++; return MathF.Cos(x);}
    public static float Abs(float x)=>MathF.Abs(x);
    public static float Sqrt(float x)=>MathF.Sqrt(x);
    public static float Max(float a,float b)=>MathF.Max(a,b);
  }
  static float Smooth(float a,float b,float value){float t=Math.Clamp((value-a)/(b-a),0,1);return t*t*(3f-2f*t);}
  Vector3[] discNormal;
  float[] discAlbedo, discAlpha;
  Color[] discTint;
  float saturnTransmission=.743f;
  Color saturnLight=new(.6f,.7f,.8f);
  public static void Test(){
    var s=new Sphere();
    s.BuildSaturn();
    int n=0;
    for(int j=0;j<64;j++){
      var light=new Vector3(MathF.Sin(j*.38f),MathF.Cos(j*.45f),MathF.Cos(j*.38f)).normalized;
      Mathf.Trig=0;
      s.DrawSaturn(light);
      if(Mathf.Trig>0) throw new Exception("per-vertex trig");
      for(int k=0;k<s.discNormal.Length;k++){
        Vector3 normal=s.discNormal[k];
        float lat=normal.y;
        float belts=.98f+.032f*Mathf.Sin(33f*lat)+.035f*Mathf.Cos(67f*lat)+.012f*Mathf.Cos(113f*lat)-.18f*Smooth(.60f,.96f,Mathf.Abs(lat));
        float sunlit=Mathf.Sqrt(Mathf.Max(0f,.033f+Vector3.Dot(normal,light)));
        float limb=.77f+.23f*-normal.z;
        var c=Color.Lerp(new Color(.068f,.083f,.11f),s.saturnLight*(belts*limb),sunlit);
        if(s.discTint[k]!=Tint(c,s.saturnTransmission*Smooth(.005f,.17f,-normal.z))) throw new Exception("colour mismatch "+k);
        n++;
      }
    }
    Console.WriteLine("PASS "+n+" Saturn vertex colour/alpha comparisons. "+Mathf.Trig+" trig calls saved per visible draw.");
    s.CheckAtmosphere();
  }
}
