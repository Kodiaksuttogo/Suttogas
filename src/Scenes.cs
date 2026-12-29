namespace Suttogas
{
    /// <summary>A hét hangulat képe. Mindegyik a borító színeiből és a zene mozgásából készül, a videokártyán.</summary>
    static class Scenes
    {
        public const string Main = @"#version 330
out vec4 o;
uniform vec2 uRes; uniform float uT, uKick, uLevel, uBass, uMix, uScroll;
uniform float uBand[32]; uniform vec3 uCol[4]; uniform vec4 uCard; uniform float uRing[4];
uniform int uA, uB, uRound; uniform float uSpin;
uniform sampler2D uBlur, uCover, uHist;

float h1(float n){ return fract(sin(n*127.1)*43758.5453); }
float h2(vec2 p){ p=fract(p*vec2(123.34,456.21)); p+=dot(p,p+45.32); return fract(p.x*p.y); }
vec3 h3(vec2 p){ vec3 q=fract(vec3(p.xyx)*vec3(.1031,.1030,.0973)); q+=dot(q,q.yxz+33.33); return fract((q.xxy+q.yzz)*q.zyx); }
float ns(vec2 p){ vec2 i=floor(p),f=fract(p); f=f*f*f*(f*(f*6.-15.)+10.); return mix(mix(h2(i),h2(i+vec2(1,0)),f.x),mix(h2(i+vec2(0,1)),h2(i+vec2(1,1)),f.x),f.y); }
float fbm(vec2 p){ float a=.5,s=0.; mat2 m=mat2(.8,.6,-.6,.8); for(int i=0;i<5;i++){ s+=a*ns(p); p=m*p*2.03+7.1; a*=.5; } return s; }
float lum(vec3 c){ return dot(c,vec3(.299,.587,.114)); }
vec3 sat(vec3 c,float s){ return mix(vec3(lum(c)),c,s); }
float band(float x){ x=clamp(x,0.,1.)*30.99; int i=int(x); return mix(uBand[i],uBand[i+1],fract(x)); }

// A borito szetmosva, sima atmenetekkel (a kis kep pontjai ne latszodjanak).
vec3 soft(vec2 q){ q=vec2(q.x,1.-q.y); vec2 n=vec2(textureSize(uBlur,0)),p=q*n-.5,i=floor(p),f=p-i; vec2 a=f*f*(3.-2.*f);
 vec3 s=vec3(0); float w=0.; for(int y=-1;y<=2;y++) for(int x=-1;x<=2;x++){ vec2 d=vec2(x,y)-f; float k=exp(-dot(d,d)*1.1); s+=k*texture(uBlur,(i+vec2(x,y)+.5)/n).rgb; w+=k; } return s/w; }
vec2 crop(vec2 uv){ return vec2(uv.x,.5+(uv.y-.5)*uRes.y/uRes.x); }
vec3 cov(vec2 q,float lod){ return textureLod(uCover,vec2(q.x,1.-q.y),lod).rgb; }

// ---------- Sad: eso az uvegen, mogotte a borito ----------
vec2 drops(vec2 p,float t){
 float h=0.,c=0.;
 for(int s=0;s<2;s++){ float k=15.+float(s)*14.; vec2 g=p*k+float(s)*3.7,id=floor(g); vec3 r=h3(id+float(s)*31.7); vec2 f=fract(g)-.5-(r.xy-.5)*.55;
  float life=fract(t*.035+r.z*7.),a=smoothstep(0.,.04,life)*smoothstep(1.,.55,life),z=(.07+.16*r.z*r.x)*step(.35,r.y),d=length(f*vec2(1.,.9))/max(z,.001);
  h=max(h,(1.-smoothstep(.1,1.,d))*a*(.45+.4*r.x)); c=max(c,(1.-smoothstep(.8,1.1,d))*a); }
 for(int i=0;i<3;i++){ float n=4.5+float(i)*3.2,x=p.x*n+float(i)*.37,cx=floor(x); vec3 r=h3(vec2(cx,float(i)*17.+3.)); float tt=t*(.045+.07*r.x)*(1.+.25*float(i))+r.y*10.,cy=floor(tt),u=fract(tt); vec3 q=h3(vec2(cx*1.7+cy*3.1,float(i)*50.+cy));
  if(q.x>.72) continue;
  float y=.62-1.75*(u+.034*sin(u*26.+r.z*6.)),wob=.06*sin(p.y*7.+q.y*6.)+.025*sin(p.y*19.+q.z*6.),fx=(fract(x)-.5-(q.y-.5)*.3-wob)/n,fy=p.y-y,w=.0095+.0085*q.z;
  float d=length(vec2(fx,fy*(fy>0.?.55:1.)))/w; h=max(h,1.-smoothstep(.12,1.,d)); c=max(c,1.-smoothstep(.8,1.15,d));
  if(fy>0.){ float k=1.-clamp(fy/(.3+.4*q.z),0.,1.),tw=w*(.35+.3*k)*sqrt(k)+.0001,tr=(1.-smoothstep(.35,1.,abs(fx)/tw))*k; h=max(h,tr*(.28+.2*sin(p.y*140.+q.x*40.+3.*sin(p.y*47.)))); c=max(c,tr*.9); } }
 return vec2(h,c); }
vec3 sad(vec2 uv,vec2 p){
 float e=.0016; vec2 d=drops(p,uT); vec2 n=vec2(drops(p+vec2(e,0),uT).x-d.x,drops(p+vec2(0,e),uT).x-d.x)/e;
 vec3 fog=soft(crop(uv)); float dark=smoothstep(.2,.03,lum(fog)); fog=mix(fog,uCol[2]*(.75+.5*uv.y),dark); vec2 q=crop(uv)-n*.0024; vec3 clear=mix(cov(q,3.2),uCol[0]*(.45+.9*(1.-uv.y)),dark);
 vec3 c=mix(fog*.62,clear*1.05,d.y);
 c=mix(sat(c,.55),c*vec3(.72,.86,1.08),.45);
 float shine=clamp(dot(normalize(vec3(-n*.03,1.)),normalize(vec3(-.5,.75,.5)))-.62,0.,1.); c+=shine*d.y*.35*vec3(.8,.9,1.)*(.3+lum(fog));
 float mist=fbm(p*1.4+vec2(uT*.015,-uT*.02)); c*=.52+.28*mist+.05*uBass; c+=vec3(.012,.018,.028);
 return c; }

// ---------- Moody: lassan kavargo fust ----------
vec3 moody(vec2 uv,vec2 p){
 float t=uT*.045; vec2 q=p*1.15; vec2 w=vec2(fbm(q+vec2(t,-t*.6)),fbm(q+vec2(5.2-t*.7,1.3+t))); vec2 v=vec2(fbm(q+2.1*w+vec2(1.7,9.2)+t*1.3),fbm(q+2.1*w+vec2(8.3,2.8)-t));
 float f=fbm(q+2.4*v),g=fbm(q*1.7+3.*w-t);
 float body=smoothstep(.28,.82,f),wisp=pow(1.-abs(2.*g-1.),7.);
 vec3 c=mix(uCol[2]*.05,uCol[0]*.62,body*body); c=mix(c,uCol[1]*.72,smoothstep(.45,.85,v.x)*.55);
 c+=uCol[0]*wisp*body*(.16+.32*uBass)+uCol[3]*pow(max(0.,1.-length(p-vec2(.45,.12))*1.05),2.5)*(.16+.24*uBass);
 c*=.25+1.05*smoothstep(1.15,.1,length(p*vec2(.75,1.)-vec2(.12,.02)));
 return sat(c,.9)+vec3(.006,.006,.01); }

// ---------- Calm: a borito tukorkepe allo vizen ----------
vec3 sky(vec2 q){ float h=clamp((q.y+.16)/.66,0.,1.); vec3 t=sat(mix(uCol[1],uCol[2],.25),1.7)*.46,m=sat(mix(uCol[0],uCol[3],.35),1.3)*.6; vec3 c=mix(sat(uCol[0],1.25)*.8,m,smoothstep(0.,.16,h)); c=mix(c,t,smoothstep(.06,.62,h)); c*=1.-.35*smoothstep(.5,1.,h);
 float d=length((q-vec2(uCard.x,-.04))*vec2(.8,1.25)); c+=mix(uCol[0],vec3(1.,.9,.78),.3)*exp(-d*3.6)*(.46+.14*uBass); return c; }
vec3 calm(vec2 uv,vec2 p){
 float hy=uCard.y-uCard.w-.022; if(p.y>hy) return sky(p)*.86;
 float d=hy-p.y,z=1./(d+.035); vec2 g=vec2(p.x*z*2.2,z*2.6); float t=uT*.32;
 float n=ns(g*vec2(1.,1.9)+vec2(t*.5,t))+.5*ns(g*vec2(2.3,4.1)-vec2(t*.6,-t*1.6)); n=(n/1.5-.5);
 for(int i=0;i<4;i++) if(uRing[i]<1.4){ float r=length(vec2((p.x-uCard.x)*.55,d*2.3-.1)),k=(r-uRing[i]*.62)*26.; n+=.5*exp(-k*k)*sin(k*3.)*(1.-uRing[i]/1.4); }
 float amp=.012+.075*d; vec2 q=vec2(p.x+n*amp*1.3,hy+d+n*amp*1.7);
 vec3 c=sky(q)*.8; vec2 k=(q-uCard.xy)/uCard.zw; float in_=(1.-smoothstep(.985,1.,abs(k.x)))*(1.-smoothstep(.985,1.,abs(k.y)));
 vec3 im; if(uRound==0) im=cov(k*.5+.5,1.5+d*7.); else { float L=length(k),lb=uRound==1?.40:.62,a=uRound==1?uSpin:0.; in_=1.-smoothstep(.98,1.,L); vec2 r=vec2(cos(a)*k.x-sin(a)*k.y,sin(a)*k.x+cos(a)*k.y); im=mix(uRound==1?vec3(.05)+.05*pow(max(0.,cos(2.*(atan(k.y,k.x)+.7))),8.):c*1.15,cov(r/lb*.5+.5,1.5+d*7.),1.-smoothstep(lb-.02,lb+.01,L)); }
 c=mix(c,im*.86,in_*(.7*exp(-d*4.6)));
 c*=mix(1.,.34,smoothstep(0.,.5,d)); c+=vec3(1.)*pow(max(0.,n),3.)*.5*exp(-d*7.)*lum(uCol[0]);
 return mix(c,sky(vec2(p.x,hy))*.86,exp(-d*90.)*.7); }

// ---------- Dreamy: sarki feny es csillagok ----------
vec3 dreamy(vec2 uv,vec2 p){
 vec3 c=mix(uCol[2]*.14,uCol[1]*.09,uv.y)+vec3(.008,.01,.025);
 for(int s=0;s<3;s++){ float k=26.+float(s)*22.; vec2 g=(p+vec2(uT*.0016*float(s+1),0))*k,id=floor(g); vec3 r=h3(id+float(s)*9.1); vec2 f=fract(g)-.5-(r.xy-.5)*.7; float tw=.55+.45*sin(uT*(.6+r.x*1.8)+r.y*6.3); c+=step(.86,r.z)*smoothstep(-.32,.12,p.y)*tw*exp(-dot(f,f)*(260.-60.*float(s)))*(.85-.2*float(s))*mix(vec3(1.),uCol[1]*1.4,.35); }
 for(int i=0;i<3;i++){ float fi=float(i),t=uT*(.03+.011*fi); vec2 q=vec2(p.x*(.85+.25*fi)+fi*3.1,t); float y0=-.17+.13*fi+.36*(fbm(q*1.25+t)-.5)+.05*sin(p.x*2.3+t*3.+fi*2.);
  float y=p.y-y0,ray=.55+.45*ns(vec2(p.x*(16.+7.*fi)+3.*ns(vec2(p.x*3.,t*2.)),t*5.)),fall=smoothstep(-.035,.03,y)*exp(-max(y,0.)*(4.1-.5*fi)*(1.25-.5*ray));
  float wide=.35+.65*smoothstep(.25,.75,ns(vec2(p.x*1.3+fi*5.,t*2.4)));
  vec3 a=mix(uCol[i],vec3(lum(uCol[i])*.8+.2),.12); a=mix(a*1.05,uCol[(i+1)%4],clamp(y*2.4,0.,1.)); a*=min(1.,.42/max(lum(a),.01)); c+=sat(a,1.2)*fall*wide*(.82+.4*uLevel)*(.7+.5*ray); }
 float cl=fbm(p*vec2(1.6,3.2)+vec2(uT*.018,0)); c=mix(c,mix(uCol[0],uCol[1],.5)*.3,smoothstep(-.1,-.55,p.y)*smoothstep(.3,.75,cl)*.8);
 return c; }

// ---------- Happy: napfeny, bokeh, hullamzo szalagok ----------
vec3 happy(vec2 uv,vec2 p){
 vec3 a=mix(uCol[0],vec3(1.,.86,.62),.38),b=mix(uCol[0],vec3(1.,.55,.38),.35); vec3 c=mix(b*.72,a*.86,smoothstep(-.6,.6,p.y+.32*p.x+.12*sin(uT*.12)));
 float sun=length(p-vec2(-.72,.56)); c+=vec3(1.,.9,.7)*(.42*exp(-sun*2.3)+.05*sin(atan(p.y-.56,p.x+.72)*14.+uT*.08)*exp(-sun*1.7));
 for(int i=0;i<18;i++){ float f=float(i); vec3 r=vec3(h1(f+1.3),h1(f*2.7+4.1),h1(f*5.3+8.7)); float sp=.018+.03*r.z; vec2 q=vec2((r.x-.5)*2.1+.05*sin(uT*.25+f),fract(r.y+uT*sp)*1.5-.75); float R=.03+.085*r.z*r.z+.006*uKick,d=length(p-q);
  float disc=1.-smoothstep(R-.004-.018*r.x,R+.004+.018*r.x,d),rim=smoothstep(R*.72,R,d)*disc; c+=mix(uCol[i%4],vec3(1.,.95,.85),.5)*(disc*.075+rim*.075)*(.6+.6*r.y)*(1.+.5*uKick)*smoothstep(.75,.5,abs(q.y)); }
 for(int i=0;i<4;i++){ float f=float(i),x=p.x*.5+.5,l=-.21-.085*f+.045*sin(p.x*(1.9+.35*f)+uT*(.34+.07*f)+f*1.9)+.05*band(.02+.17*f+.12*sin(p.x*1.1+f))*(1.-.5*x);
  float m=smoothstep(0.,.0022,l-p.y); vec3 k=mix(uCol[(i+1)%4],a,.18)*(.95-.06*f); k=mix(sat(k,1.15),b,.1*f); k*=min(1.,.52/max(lum(k),.01)); k+=.16*exp(-(l-p.y)*26.)*vec3(1.,.93,.8); c=mix(c,k,m*.93); }
 return c; }

// ---------- Energetic: a hangzas mint hegylanc, ami tavolodik toled ----------
float ridge(float x,int i){ float u=(clamp(x*.86,0.,1.)*.94+.03)*32.-.5,k=floor(u),f=u-k; vec4 w=vec4((1.-f)*(1.-f)*(1.-f),3.*f*f*f-6.*f*f+4.,-3.*f*f*f+3.*f*f+3.*f+1.,f*f*f)/6.; float y=(float(i)+.5)/64.;
 return w.x*texture(uHist,vec2((k-.5)/32.,y)).r+w.y*texture(uHist,vec2((k+.5)/32.,y)).r+w.z*texture(uHist,vec2((k+1.5)/32.,y)).r+w.w*texture(uHist,vec2((k+2.5)/32.,y)).r; }
vec3 energetic(vec2 uv,vec2 p){
 vec3 c=soft(crop(uv))*.12+uCol[2]*.03; float d=length((p-vec2(.28,.1))*vec2(.62,1.1)); c+=uCol[1]*exp(-d*3.2)*(.2+.32*uBass); c+=uCol[0]*exp(-abs(p.y-.13)*15.)*.12*(.6+uLevel);
 float asp=uRes.x/uRes.y*.5; const float R=30.;
 vec3 sum=vec3(0.); float left=1.;
 for(int i=0;i<30;i++){ float z=(float(i)+uScroll)/R,y=mix(-.6,.13,1.-pow(1.-z,1.75)),x=(sqrt((p.x-.3)*(p.x-.3)+.0022)-.03)/asp;
  float edge=1.-smoothstep(.55,1.12,x),v=ridge(x,i); edge*=mix(.3,1.,smoothstep(-.5,.25,p.x)); float v2=ridge(x+.004,i),am=edge*.23*(1.-.62*z),l=y+v*am+.004*sin(p.x*9.+float(i)),sl=(v2-v)*am/(.004*asp),st=1./(1.+sl*sl);
  float px=(l-p.y)*1080.,q=px*sqrt(st); if(q<-3.) continue;
  float a=smoothstep(-.6,.6,q),fade=1.-smoothstep(.55,1.,z); vec3 li=mix(uCol[0],uCol[1],z)*1.25+.12; vec3 in_=mix(vec3(.012,.012,.018)+li*.05*v*edge,c,smoothstep(.75,1.,z));
  sum+=left*(a*in_+li*(exp(-q*q*.42)*(.35+.65*edge)+a*.16*exp(-max(px,0.)*.055)*(.25+v))*(.28+.72*fade)*(.8+.35*uKick)); left*=1.-a; if(left<.01) break; }
 return sum+left*c; }

// ---------- Intense: a borito bordazott uveg mogott, a bordakat a hang mozgatja ----------
vec3 intense(vec2 uv,vec2 p){
 float n=46.,x=uv.x*n,i=floor(x),f=fract(x)-.5,u=(i+.5)/n,b=band(abs(u-.5)*1.9);
 vec2 q=vec2(u+f*(.095+.05*b)+.012*sin(uT*.21+i*.4),uv.y+(h1(i)-.5)*.05+(mod(i,2.)*2.-1.)*b*.09); q=(q-.5)*.92+.5;
 vec3 c=mix(cov(crop(q),4.2),soft(crop(q)),.42); c=sat(c,1.25); c=c*c*(3.-2.*c);
 float edge=pow(abs(f)*2.,7.),lit=pow(max(0.,.5+f*.95),2.5); c*=.36+.5*lit; c+=c*edge*.7; c*=1.-.45*smoothstep(.42,.5,-f);
 float beam=exp(-abs(uv.y-.5)*mix(9.,3.,b))*b; c+=mix(uCol[0],vec3(1.,.5,.35),.25)*beam*(.16+.2*uKick)*(.4+lit);
 for(int k=0;k<16;k++){ float g=float(k); vec3 r=vec3(h1(g+.7),h1(g*3.1+2.),h1(g*7.7+5.)); vec2 s=vec2((r.x-.5)*2.+.07*sin(uT*(.5+r.z)+g),fract(r.y+uT*(.03+.06*r.z))*1.2-.6); float d=length(p-s); c+=mix(uCol[0],vec3(1.,.62,.3),.6)*exp(-d*d*(52000.-30000.*r.z))*.9*(.4+.8*uBass)*smoothstep(.6,.2,abs(s.y)); }
 return c*(.42+.5*smoothstep(1.2,.2,length(p*vec2(.8,1.))))*(1.+.12*uKick); }

vec3 scene(int k,vec2 uv,vec2 p){ if(k==0) return sad(uv,p); if(k==1) return moody(uv,p); if(k==2) return calm(uv,p); if(k==3) return dreamy(uv,p); if(k==4) return happy(uv,p); if(k==5) return energetic(uv,p); return intense(uv,p); }
void main(){ vec2 uv=gl_FragCoord.xy/uRes,p=(gl_FragCoord.xy-.5*uRes)/uRes.y; vec3 c;
 if(uMix<=0.) c=scene(uA,uv,p); else { float m=smoothstep(0.,1.,clamp(uMix*1.8-.8*fbm(p*2.+3.),0.,1.)); if(m<=0.) c=scene(uA,uv,p); else if(m>=1.) c=scene(uB,uv,p); else c=mix(scene(uA,uv,p),scene(uB,uv,p),m); }
 o=vec4(max(c,0.),1.); }";

        /// <summary>A kész kép a képernyőre: finom szemcse a sávosodás ellen, és halvány árnyék a szövegek alá.</summary>
        public const string Final = @"#version 330
out vec4 o; uniform sampler2D uTex; uniform vec2 uRes; uniform float uFade,uT,uPart; uniform vec4 uShade;
float r(vec2 p){ return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715)))); }
void main(){ vec2 uv=gl_FragCoord.xy/uRes; vec3 c=texture(uTex,uv*uPart).rgb; c=c/(1.+max(max(c.r,max(c.g,c.b))-.82,0.)*.8);
 c*=1.-uShade.x*smoothstep(.34,0.,uv.y); c*=1.-uShade.y*smoothstep(.75,0.,uv.x); c*=1.-uShade.z*smoothstep(.82,1.,uv.y); c*=1.-uShade.w*smoothstep(.32,.56,uv.x);
 c*=uFade; o=vec4(c+(r(gl_FragCoord.xy+mod(floor(uT*60.),64.)*5.6)-.5)/255.,1); }";

        public const string QuadV = @"#version 330
uniform vec4 uBox; uniform vec2 uRes; uniform float uGrow; out vec2 v;
void main(){ vec2 k=vec2(gl_VertexID&1,gl_VertexID>>1); vec2 px=uBox.xy-uGrow+k*(uBox.zw+2.*uGrow); v=px-uBox.xy; gl_Position=vec4(px.x/uRes.x*2.-1.,1.-px.y/uRes.y*2.,0,1); }";
        /// <summary>0: kész kép (szöveg), 1: lekerekített borító, 2: lekerekített szín, 3: puha árnyék, 4: szöveg más színnel, 5: bakelit, 6: hanglenyomat, 7: hangkar, 8: üveglap a háttér fölött.</summary>
        public const string QuadF = @"#version 330
in vec2 v; out vec4 o; uniform vec4 uBox,uInk; uniform int uKind; uniform float uR,uGrow,uSwap; uniform sampler2D uTex,uOld; uniform vec4 uFit,uFitOld,uC0,uC1,uArm; uniform float uSpin,uPos,uPart; uniform vec2 uRes; uniform sampler2D uPrint;
vec3 art(vec2 q){ vec3 c=texture(uTex,uFit.xy+q*uFit.zw).rgb; if(uSwap<1.) c=mix(texture(uOld,uFitOld.xy+q*uFitOld.zw).rgb,c,uSwap); return c; }
float seg(vec2 p,vec2 a,vec2 b){ vec2 d=b-a; return length(p-a-d*clamp(dot(p-a,d)/dot(d,d),0.,1.)); }
vec4 over(vec4 b,vec3 c,float a){ return vec4(c*a+b.rgb*(1.-a),a+b.a*(1.-a)); }
// A barazda sugara az ido: kivul a szam eleje, belul a vege, es a hangos reszek vilagosabbak, mint egy igazi lemezen.
vec4 record(vec2 c){ float R=length(c),px=2./uBox.z,an=atan(c.y,c.x),tm=(.955-R)/.505; if(R>1.02) return vec4(0);
 float on=step(0.,tm)*step(tm,1.),lv=texture(uPrint,vec2(tm,.25)).r*on,g=(.5+.5*sin(R*uBox.z*1.05))*on; float heard=step(tm,uPos);
 vec3 k=vec3(.026)+g*.016+lv*lv*.055; k+=uC0.rgb*lv*heard*.085; k*=1.-.5*smoothstep(.004,.0,abs(fract(tm*6.)-.02)*.17)*on;
 float s=pow(max(0.,cos(2.*(an+.72))),14.),s2=pow(max(0.,cos(2.*(an-.35))),40.); k+=vec3(1.,.985,.96)*(s*.13+s2*.05)*(.55+.45*g+.5*lv);
 k+=uC0.rgb*exp(-pow((tm-uPos)*70.,2.))*.30*on; k+=.10*smoothstep(.985,.995,R)*(.3+.7*s);
 float lb=.40; float ca=cos(uSpin),sa=sin(uSpin); vec2 r=vec2(ca*c.x+sa*c.y,-sa*c.x+ca*c.y); vec3 l=art(r/lb*.5+.5)*(.94+.10*s); k=mix(k,l,smoothstep(px,-px,R-lb)); k=mix(k,vec3(0.),.55*smoothstep(.012,0.,abs(R-lb)));
 k=mix(k,vec3(.55),smoothstep(px,-px,R-.030)); k=mix(k,vec3(.02),smoothstep(px,-px,R-.019)); float a=smoothstep(px,-px,R-1.+px); return vec4(k*a,a)*uInk.a; }
// uArm: a kar tengelye es a tu helye a lemez sugaraban merve
vec4 arm(vec2 c){ vec2 P=uArm.xy,T=uArm.zw,d=normalize(T-P),n=vec2(-d.y,d.x); float px=2./uBox.z; vec4 o=vec4(0);
 vec2 E=T-d*.15,B=P-d*.21; vec2 q=c-vec2(.022,.040); float sh=min(min(seg(q,P,E)-.016,seg(q,E,T)-.03),min(length(q-P)-.118,seg(q,P-d*.12,B)-.045)); o=over(o,vec3(0.),.42*smoothstep(.055,-.02,sh));
 float b=length(c-P); vec3 m=vec3(.115)+.10*smoothstep(.9,-1.,(c.y-P.y)/.115); m+=.16*smoothstep(.010,0.,abs(b-.108)); o=over(o,m,smoothstep(px,-px,b-.115));
 float w=dot(c-P,n); vec3 st=vec3(.80,.81,.84)*(.62+.5*smoothstep(.016,-.016,w));
 o=over(o,vec3(.30,.305,.32)*(.7+.6*smoothstep(.045,-.045,w)),smoothstep(px,-px,seg(c,P-d*.12,B)-.040)); o=over(o,st,smoothstep(px,-px,seg(c,P-d*.12,E)-.0125));
 o=over(o,vec3(.17)+.10*smoothstep(.03,-.03,w),smoothstep(px,-px,seg(c,E,T-d*.02)-.028)); o=over(o,uC0.rgb,smoothstep(px,-px,seg(c,T-d*.030-n*.012,T-d*.030+n*.012)-.006));
 float pv=length(c-P); o=over(o,vec3(.34)+.25*smoothstep(.05,-.05,c.y-P.y),smoothstep(px,-px,pv-.052)); return o*uInk.a; }
vec4 ring(vec2 c){ float R=length(c),px=2./uBox.z,N=180.; float cv=.60; vec4 o=vec4(art(c/cv*.5+.5),1.)*smoothstep(px,-px,R-cv);
 float k=fract(atan(c.x,-c.y)/6.2831853+1.)*N; int i=int(k); float f=fract(k)-.5,lv=texelFetch(uPrint,ivec2(i,0),0).r,br=texelFetch(uPrint,ivec2(i,1),0).r,at=uPos*N,h=max(.0085,px*.75);
 float now=exp(-pow((float(i)+.5-at)*.7,2.)),len=.004+.30*lv*(1.+.10*now*uC1.a),r0=.685; float d=length(vec2(f*R*6.2831853/N,R-clamp(R,r0,r0+len)))-h; float a=smoothstep(px,-px,d);
 vec3 t=mix(uC0.rgb,uC1.rgb,br); t=mix(t,vec3(1.),.10+.55*now); float al=lv>0.?(float(i)<=at?1.:.45):.20; if(lv<=0.) t=vec3(1.); return (o+vec4(t*al,al)*a*(1.-o.a))*uInk.a; }
float box(vec2 p,float r){ vec2 h=uBox.zw*.5,q=abs(p-h)-h+r; return length(max(q,0.))+min(max(q.x,q.y),0.)-r; }
void main(){
 if(uKind==0){ o=texture(uTex,v/uBox.zw)*uInk.a; return; }
 if(uKind==4){ float t=texture(uTex,v/uBox.zw).a*uInk.a; o=vec4(uInk.rgb*t,t); return; }
 if(uKind>=5&&uKind<8){ vec2 c=v/(uBox.z*.5)-1.; o=uKind==5?record(c):uKind==6?ring(c):arm(c); return; }
 float d=box(v,uR);
 // Üveg: a mögötte lévő kép elmosva, a szélénél kicsit megtörve, felül világosabb peremmel. uInk: fényerő, alapszín, telítettség, átlátszóság.
 if(uKind==8){ vec2 n=vec2(dFdx(d),dFdy(d)),q=vec2(uRes.y/uRes.x,1.); float a=clamp(.5-d,0.,1.)*uInk.a,rim=smoothstep(-16.,0.,d); if(a<=0.){ o=vec4(0); return; } vec2 uv=gl_FragCoord.xy/uRes-n*q*rim*rim*.045; vec3 c=vec3(0);
  for(int i=0;i<30;i++){ float f=sqrt((float(i)+.5)/30.)*.055,g=float(i)*2.39996; c+=textureLod(uTex,clamp(uv+vec2(cos(g),sin(g))*q*f,.002,.998)*uPart,0.).rgb; } c/=30.; c/=1.+max(max(c.r,max(c.g,c.b))-.82,0.)*.8;
  c=max(vec3(0),mix(vec3(dot(c,vec3(.3,.59,.11))),c,uInk.b))*uInk.r+uInk.g; c+=smoothstep(1.7,.2,abs(d+1.))*(.08+.16*smoothstep(uBox.w,0.,v.y)); o=vec4(c*a,a); return; }
 if(uKind==3){ float a=1.-smoothstep(-uGrow*.6,uGrow,d); o=vec4(0,0,0,a*a*uInk.a); return; }
 float a=clamp(.5-d,0.,1.)*uInk.a;
 if(uKind==2){ o=vec4(uInk.rgb*a,a); return; }
 o=vec4(art(v/uBox.zw)*a,a); }";
    }
}
