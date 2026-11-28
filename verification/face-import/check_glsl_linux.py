import ctypes as c, pathlib
E=c.CDLL('libEGL.so.1'); G=c.CDLL('libGL.so.1')
P=c.c_void_p; I=c.c_int; U=c.c_uint; F=c.c_float

def fn(lib,n,r,args):
 f=getattr(lib,n);f.restype=r;f.argtypes=args;return f
get=fn(E,'eglGetPlatformDisplay',P,[U,P,c.POINTER(I)]); d=get(0x31DD,None,None)
init=fn(E,'eglInitialize',U,[P,c.POINTER(I),c.POINTER(I)]);a=I();b=I();assert init(d,c.byref(a),c.byref(b)), 'EGL init'
assert fn(E,'eglBindAPI',U,[U])(0x30A2)
attrs=(I*15)(0x3033,1,0x3040,8,0x3024,8,0x3023,8,0x3022,8,0x3021,8,0x3025,24,0x3038)
cfg=P();num=I();assert fn(E,'eglChooseConfig',U,[P,c.POINTER(I),c.POINTER(P),I,c.POINTER(I)])(d,attrs,c.byref(cfg),1,c.byref(num)) and num.value
surf=fn(E,'eglCreatePbufferSurface',P,[P,P,c.POINTER(I)])(d,cfg,(I*5)(0x3057,32,0x3056,32,0x3038));assert surf
ctx=fn(E,'eglCreateContext',P,[P,P,P,c.POINTER(I)])(d,cfg,None,(I*7)(0x3098,3,0x30FB,3,0x30FD,1,0x3038));assert ctx
assert fn(E,'eglMakeCurrent',U,[P,P,P,P])(d,surf,surf,ctx)
print('GL:',fn(G,'glGetString',c.c_char_p,[U])(0x1F02).decode(),fn(G,'glGetString',c.c_char_p,[U])(0x1F01).decode())
root=pathlib.Path(__file__).resolve().parents[2] / 'facial_studio/App/OpenGl';sh=[]
for name,kind in [('Face.vert.glsl',0x8B31),('Face.frag.glsl',0x8B30)]:
 s=fn(G,'glCreateShader',U,[U])(kind);src=c.c_char_p((root/name).read_bytes());fn(G,'glShaderSource',None,[U,I,c.POINTER(c.c_char_p),c.POINTER(I)])(s,1,c.byref(src),None);fn(G,'glCompileShader',None,[U])(s);ok=I();fn(G,'glGetShaderiv',None,[U,U,c.POINTER(I)])(s,0x8B81,c.byref(ok));buf=c.create_string_buffer(8192);fn(G,'glGetShaderInfoLog',None,[U,I,c.POINTER(I),P])(s,8192,None,buf);assert ok.value,(name,buf.value);sh.append(s);print('PASS compile',name)
prog=fn(G,'glCreateProgram',U,[])();
for s in sh:fn(G,'glAttachShader',None,[U,U])(prog,s)
fn(G,'glLinkProgram',None,[U])(prog);ok=I();fn(G,'glGetProgramiv',None,[U,U,c.POINTER(I)])(prog,0x8B82,c.byref(ok));buf=c.create_string_buffer(8192);fn(G,'glGetProgramInfoLog',None,[U,I,c.POINTER(I),P])(prog,8192,None,buf);assert ok.value,buf.value;print('PASS link')
fn(G,'glUseProgram',None,[U])(prog)
loc=fn(G,'glGetUniformLocation',I,[U,c.c_char_p]);ui=fn(G,'glUniform1i',None,[I,I]);uf=fn(G,'glUniform1f',None,[I,F]);um=fn(G,'glUniformMatrix4fv',None,[I,I,c.c_ubyte,c.POINTER(F)]);uv=fn(G,'glUniform2f',None,[I,F,F])
def si(n,v):ui(loc(prog,n.encode()),v)
def sf(n,v):uf(loc(prog,n.encode()),v)
for n in ['modelView','normalMapView','projection','cubeFromView']:um(loc(prog,n.encode()),1,0,(F*16)(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1))
uv(loc(prog,b'uvScale'),1,1)
for n,v in [('materialType',4),('eyeCube',7),('subsurfaceMap',8),('heightMap',9),('backlightMap',10)]:si(n,v)
sf('opacity',1);sf('gloss',10)
# triangle covers viewport, no diffuse texture (fallback albedo), normal facing the camera.
vao=U();vbo=U();fn(G,'glGenVertexArrays',None,[I,c.POINTER(U)])(1,c.byref(vao));fn(G,'glBindVertexArray',None,[U])(vao);fn(G,'glGenBuffers',None,[I,c.POINTER(U)])(1,c.byref(vbo));fn(G,'glBindBuffer',None,[U,U])(0x8892,vbo)
vertices=[]
for x,y in [(-1,-1),(3,-1),(-1,3)]:vertices += [x,y,-.5,0,0,1,.5,.5,1,1,1,1,0]
arr=(F*len(vertices))(*vertices);fn(G,'glBufferData',None,[U,c.c_ssize_t,P,U])(0x8892,c.sizeof(arr),arr,0x88E4)
for j,n,offset in [(0,3,0),(1,3,3),(2,2,6),(3,4,8),(4,1,12)]:
 fn(G,'glEnableVertexAttribArray',None,[U])(j);fn(G,'glVertexAttribPointer',None,[U,I,U,c.c_ubyte,I,P])(j,n,0x1406,0,52,P(offset*4))
tex=U();fn(G,'glGenTextures',None,[I,c.POINTER(U)])(1,c.byref(tex));fn(G,'glActiveTexture',None,[U])(0x84C0+8);fn(G,'glBindTexture',None,[U,U])(0x0DE1,tex);param=fn(G,'glTexParameteri',None,[U,U,I]);param(0x0DE1,0x2801,0x2600);param(0x0DE1,0x2800,0x2600);image=fn(G,'glTexImage2D',None,[U,I,I,I,I,I,U,U,P]);
fn(G,'glViewport',None,[I,I,I,I])(0,0,32,32)
def sample(mask,enabled):
 image(0x0DE1,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(*mask,255));si('hasSubsurface',enabled);fn(G,'glDrawArrays',None,[U,I,I])(4,0,3);p=(c.c_ubyte*4)();fn(G,'glReadPixels',None,[I,I,I,I,U,U,P])(16,16,1,1,0x1908,0x1401,p);error=fn(G,'glGetError',U,[])();assert not error,hex(error);return tuple(p)
a=sample((255,255,255),0);b=sample((0,0,0),1);c1=sample((255,255,255),1);assert a==b and c1!=a,(a,b,c1);print('PASS slot 2 pixel effect (disabled, black mask, white mask):',a,b,c1)
# Synthetic ELLE-style generic eye path. C# classification is covered by
# SharedPreviewRegression; here exercise the exact GLSL cubemap/scale/mask path.
active=fn(G,'glActiveTexture',None,[U]);bind=fn(G,'glBindTexture',None,[U,U]);gen=fn(G,'glGenTextures',None,[I,c.POINTER(U)])
draw=fn(G,'glDrawArrays',None,[U,I,I]);read=fn(G,'glReadPixels',None,[I,I,I,I,U,U,P]);geterr=fn(G,'glGetError',U,[])
def pixel():
 p=(c.c_ubyte*4)();read(16,16,1,1,0x1908,0x1401,p);assert not geterr();return tuple(p)
def make_texture(unit,target):
 t=U();gen(1,c.byref(t));active(0x84C0+unit);bind(target,t);param(target,0x2801,0x2600);param(target,0x2800,0x2600);return t
cube=make_texture(7,0x8513)
for side in range(6):image(0x8515+side,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(160,80,30,255))
mask_tex=make_texture(6,0x0DE1);si('eyeMask',6);si('hasEyeMask',1);si('hasEyeParameters',0);si('hasSubsurface',0);si('materialType',16)
def eye_sample(mask,scale):
 active(0x84C0+6);bind(0x0DE1,mask_tex);image(0x0DE1,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(mask,mask,mask,255));sf('eyeReflectionScale',scale);draw(4,0,3);return pixel()
e0=eye_sample(255,0);e1=eye_sample(0,.5);e2=eye_sample(255,.5)
assert e0==e1 and e2!=e0,(e0,e1,e2)
print('PASS generic eye reflection pixel effect (zero scale, black mask, white mask):',e0,e1,e2)
# Same alpha input for a low-threshold feather and a high-threshold opaque
# core. With depth testing disabled the complement itself must still suppress the
# already covered pixels, rather than depending on a depth comparison.
diffuse=make_texture(0,0x0DE1);si('diffuseMap',0);si('hasDiffuse',1);si('materialType',6);sf('eyeReflectionScale',0);si('hasEyeMask',0)
fn(G,'glUniform3f',None,[I,F,F,F])(loc(prog,b'hairColor'),1,1,1)
clear=fn(G,'glClear',None,[U]);fn(G,'glClearColor',None,[F,F,F,F])(0,0,0,1)
si('alphaFunction',4);sf('alphaThreshold',60/255);sf('coreAlphaThreshold',180/255);si('alphaBlend',1)
def hair_sample(alpha,paired):
 active(0x84C0);bind(0x0DE1,diffuse);image(0x0DE1,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(210,120,80,alpha));si('coreAlphaFunction',4 if paired else 0);clear(0x4000);draw(4,0,3);return pixel()
for a in (20,60,61,128,180,181,255):
 normal=hair_sample(a,False);paired=hair_sample(a,True)
 if a<=60:assert normal==paired==(0,0,0,255),(a,normal,paired)
 elif a<=180:assert normal==paired and normal[:3]!=(0,0,0),(a,normal,paired)
 else:assert paired==(0,0,0,255) and normal[:3]!=(0,0,0),(a,normal,paired)
print('PASS complementary alpha coverage: thresholds 60/180, inclusive/exclusive boundary samples')
# Actual two-pass depth/blending: only the opaque core writes depth, feather
# blends into background, low-alpha holes stay empty. Same shaders/GL state as renderer.
enable=fn(G,'glEnable',None,[U]);disable=fn(G,'glDisable',None,[U]);depthmask=fn(G,'glDepthMask',None,[c.c_ubyte]);depthfunc=fn(G,'glDepthFunc',None,[U]);blendfunc=fn(G,'glBlendFunc',None,[U,U]);
def pair_sample(alpha):
 active(0x84C0);bind(0x0DE1,diffuse);image(0x0DE1,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(210,120,80,alpha));depthmask(1);enable(0x0B71);depthfunc(0x0201);disable(0x0BE2);clear(0x4100)
 si('alphaBlend',0);si('coreAlphaFunction',0);sf('alphaThreshold',180/255);draw(4,0,3)
 enable(0x0BE2);depthmask(0);blendfunc(0x0302,0x0303);si('alphaBlend',1);si('coreAlphaFunction',4);sf('alphaThreshold',60/255);draw(4,0,3)
 rgba=pixel();depth=F();read(16,16,1,1,0x1902,0x1406,c.byref(depth));assert not geterr();depthmask(1);disable(0x0BE2);disable(0x0B71);return rgba,depth.value
hole=pair_sample(20);feather=pair_sample(128);core=pair_sample(255)
assert hole[0][:3]==(0,0,0) and hole[1]>.99,(hole,feather,core)
assert feather[1]>.99 and 0<feather[0][0]<core[0][0] and core[1]<.99,(hole,feather,core)
print('PASS two-pass alpha rendering (hole, feather, core; RGBA and depth):',hole,feather,core)

# R4.3: an ordinary depth-writing source-over zero-alpha fragment must
# not modify depth; keep tiny positive coverage, and preserve opt-out modes.
def invisible_depth_sample(alpha,guard,alpha_test=0,inspection=0):
 active(0x84C0);bind(0x0DE1,diffuse);image(0x0DE1,0,0x8058,1,1,0,0x1908,0x1401,(c.c_ubyte*4)(210,120,80,alpha))
 depthmask(1);enable(0x0B71);depthfunc(0x0201);enable(0x0BE2);blendfunc(0x0302,0x0303);clear(0x4100)
 si('alphaBlend',1);si('alphaFunction',alpha_test);sf('alphaThreshold',0);si('coreAlphaFunction',0);si('inspectionMode',inspection);si('discardInvisibleDepth',guard)
 draw(4,0,3);rgba=pixel();depth=F();read(16,16,1,1,0x1902,0x1406,c.byref(depth));assert not geterr();return rgba,depth.value
old=invisible_depth_sample(0,0);guarded=invisible_depth_sample(0,1);tiny=invisible_depth_sample(1,1)
assert old[1]<.99 and guarded[1]>.99 and tiny[1]<.99,(old,guarded,tiny)
assert old[0]==guarded[0],(old,guarded)
assert invisible_depth_sample(0,1,4)[1]>.99
# Debug alpha displays zero coverage as black, intentionally writing depth.
assert invisible_depth_sample(0,1,0,4)[1]<.99
si('discardInvisibleDepth',0);si('inspectionMode',0);disable(0x0BE2);disable(0x0B71);depthmask(1)
print('PASS zero-alpha depth guard, positive alpha and diagnostic visibility:',old,guarded,tiny)
