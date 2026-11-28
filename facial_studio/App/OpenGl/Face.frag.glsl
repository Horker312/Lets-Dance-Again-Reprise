// SPDX-License-Identifier: GPL-3.0-only
// See HOTMAP-NOTICE.md for the original renderer and material experiment.
#version 330 core
in vec2 texCoord;
in vec3 viewPosition, viewNormal;
in vec4 vertexColor;
in vec3 eyeDirection;
out vec4 pixel;
uniform mat4 normalMapView;
uniform mat4 cubeFromView;
uniform sampler2D diffuseMap, normalMap, tintMap, detailMap, specMap, overlayMap;
uniform samplerCube eyeCube;
uniform sampler2D eyeMask, subsurfaceMap, heightMap, backlightMap;
uniform int hasSubsurface, hasGlow, hasHeight, hasBacklight;
uniform float eyeReflectionScale;
uniform int hasEyeMask, hasEyeParameters;
uniform int hasOverlay;
uniform vec3 skinMaterialTint;
uniform int hasDiffuse, hasNormal, hasTint, hasDetail, hasSpecMap, normalMode;
uniform int coreAlphaFunction, discardInvisibleDepth;
uniform float coreAlphaThreshold;
uniform int alphaFunction, alphaBlend, doubleSided, materialType, guideLighting, inspectionMode;
uniform float alphaThreshold, opacity, gloss, specular;
uniform vec3 specularColor, hairColor, guideColor;
uniform vec3 emissiveColor;
uniform float emissiveMultiplier;

vec3 linearColor(vec3 v) {
    v = max(v, vec3(0));
    return mix(v / 12.92, pow((v + .055) / 1.055, vec3(2.4)), step(vec3(.04045), v));
}
vec3 displayColor(vec3 v) {
    v = max(v, vec3(0));
    return mix(v * 12.92, 1.055 * pow(v, vec3(1.0/2.4)) - .055, step(vec3(.0031308), v));
}
bool passesAlpha(float a, int alphaFunction, float alphaThreshold) {
    // The normalized 8-bit texture sample and the CPU threshold can differ
    // by a floating-point ULP. Treat such equalities consistently in both passes.
    const float epsilon=1e-6;
    float d=a-alphaThreshold;
    if (alphaFunction==1) return d < -epsilon;
    if (alphaFunction==2) return abs(d)<=epsilon;
    if (alphaFunction==3) return d <= epsilon;
    if (alphaFunction==4) return d > epsilon;
    if (alphaFunction==5) return abs(d)>epsilon;
    if (alphaFunction==6) return d >= -epsilon;
    return alphaFunction != 7;
}
vec3 safeUnit(vec3 value, vec3 fallback) {
    float len2=dot(value,value);
    return len2>1e-12 && !isnan(len2) && !isinf(len2) ? value*inversesqrt(len2) : fallback;
}
vec3 surfaceNormal(vec4 map) {
    vec3 dx=dFdx(viewPosition), dy=dFdy(viewPosition);
    vec3 geometric=cross(dx,dy);
    vec3 n=safeUnit(viewNormal,safeUnit(geometric,vec3(0,0,1)));
    if (hasNormal!=0 && normalMode==1) {
        vec3 transformed=mat3(transpose(inverse(normalMapView))) * (map.xzy*2.0-1.0);
        n=safeUnit(transformed,n);
    } else if (hasNormal!=0 && normalMode==2) {
        vec2 x=dFdx(texCoord), y=dFdy(texCoord);
        float det=x.x*y.y-x.y*y.x;
        if (abs(det)>1e-10) {
            vec3 t=(dx*y.y-dy*x.y)/det, b=(dy*x.x-dx*y.x)/det;
            t-=n*dot(n,t);
            if (dot(t,t)>1e-10 && dot(b,b)>1e-10) {
                t=normalize(t);
                vec3 perpendicular=cross(n,t);
                float handedness=dot(perpendicular,normalize(b));
                if(abs(handedness)>1e-6) {
                    b=perpendicular*sign(handedness);
                    vec3 mapped=mat3(t,b,n)*(map.xyz*2.0-1.0);
                    n=safeUnit(mapped,n);
                }
            }
        }
    }
    return !gl_FrontFacing && doubleSided!=0 ? -n : n;
}
void main() {
    if (materialType==-1) {
        vec3 axis=normalize(cross(dFdx(viewPosition),dFdy(viewPosition)));
        float light=guideLighting!=0 ? .61+.39*max(dot(axis,normalize(vec3(.4,.7,1))),0) : 1.0;
        pixel=vec4(guideColor*light,1);
        return;
    }
    vec2 uv=texCoord;
    if(hasHeight!=0){
        // Small single-step parallax approximation for authored height materials.
        vec3 dx=dFdx(viewPosition),dy=dFdy(viewPosition);
        vec2 ux=dFdx(texCoord),uy=dFdy(texCoord);
        float det=ux.x*uy.y-ux.y*uy.x;
        if(abs(det)>1e-10){
            vec3 t=(dx*uy.y-dy*ux.y)/det,b=(dy*ux.x-dx*uy.x)/det;
            if(dot(t,t)>1e-10&&dot(b,b)>1e-10&&dot(viewPosition,viewPosition)>1e-10){
                vec3 v=normalize(-viewPosition);
                uv+=vec2(dot(v,normalize(t)),dot(v,normalize(b)))*(texture(heightMap,texCoord).r-.5)*.025;
            }
        }
    }
    vec4 base=hasDiffuse!=0 ? texture(diffuseMap,uv) : vec4(.81,.69,.60,1);
    float coverage=clamp(base.a*opacity*vertexColor.a,0.0,1.0);
    // Debug geometry modes deliberately show even alpha-discarded fragments.
    // They do not modify the material, vertex buffers or source mesh.
    if(inspectionMode==2){
        vec3 n=safeUnit(viewNormal,vec3(0,0,1));
        float l=.35+.65*abs(dot(n,normalize(vec3(.35,.45,.82))));
        pixel=vec4(vec3(.7,.75,.8)*l,1);return;
    }
    if(inspectionMode==3){
        vec2 st=fract(texCoord),g=fract(texCoord*8.0);
        float line=step(.94,max(g.x,g.y));
        pixel=vec4(mix(vec3(st,.5),vec3(1),line),1);return;
    }
    if(inspectionMode==4){pixel=vec4(vec3(coverage),1);return;}
    if (!passesAlpha(coverage,alphaFunction,alphaThreshold)) discard;
    // Ordinary straight-alpha source-over has no visible contribution at
    // exactly zero coverage. Do not let that invisible pixel occlude later
    // shapes in the preview. Preserve tiny positive alpha and other blends.
    if (discardInvisibleDepth!=0 && coverage==0.0) discard;
    // Only a proven coplanar cutout/feather pair shares this upper coverage
    // threshold. Avoid re-blending its already depth-writing opaque core.
    if (coreAlphaFunction!=0 && passesAlpha(coverage,coreAlphaFunction,coreAlphaThreshold)) discard;
    if(inspectionMode==1){pixel=vec4(base.rgb,alphaBlend!=0?coverage:1);return;}
    if (materialType==4 && hasTint!=0) {
        vec3 tint=texture(tintMap,texCoord).rgb;
        base.rgb*=base.rgb+2.0*tint*(1.0-base.rgb);
    }
    if (materialType==4 && hasDetail!=0)
        base.rgb *= (texture(detailMap,texCoord).rgb + vec3(1.0,0.0,1.0)/255.0)*(255.0/64.0);
    vec3 tint = materialType==6 ? mix(vec3(1),hairColor,vertexColor.g) : materialType==5 ? vertexColor.rgb*skinMaterialTint : vertexColor.rgb;
    vec3 albedo=linearColor(clamp(base.rgb,0,1))*linearColor(tint);
    if (hasOverlay!=0) {
        vec4 overlay=texture(overlayMap,texCoord);
        albedo=mix(albedo,linearColor(overlay.rgb),overlay.a);
    }
    vec4 map=hasNormal!=0 ? texture(normalMap,uv) : vec4(.5,.5,1,1);
    vec3 n=surfaceNormal(map);
    vec3 l=normalize(vec3(.35,.45,.82)), h=safeUnit(l+safeUnit(-viewPosition,vec3(0,0,1)),l);
    float lit=max(dot(n,l),0);
    float mask=hasSpecMap!=0 ? texture(specMap,uv).r : (hasNormal!=0 && normalMode==2 ? map.a : 1.0);
    vec3 highlight=.7*specularColor*(specular*mask*pow(max(dot(n,h),0),gloss)*lit);
    vec3 reflectedLight=vec3(0);
    if (eyeReflectionScale>0 && dot(viewPosition,viewPosition)>1e-7) {
        vec3 eyeNormal=hasEyeParameters!=0 && dot(eyeDirection,eyeDirection)>1e-7 ? normalize(eyeDirection) : n;
        vec3 ray=mat3(cubeFromView)*reflect(normalize(viewPosition),eyeNormal);
        float eyeMaskValue=hasEyeMask!=0 ? texture(eyeMask,texCoord).r : 1.0;
        reflectedLight=linearColor(texture(eyeCube,ray).rgb)*eyeMaskValue*eyeReflectionScale;
    }
    // Skyrim's slot 2 is subsurface/skin tint for FaceGen, not a second diffuse
    // or unconditional glow. Approximate scattered light on the unlit side.
    vec3 scatter=hasSubsurface!=0 ? albedo*linearColor(texture(subsurfaceMap,uv).rgb)*(.18*(1.0-lit)) : vec3(0);
    vec3 glow=hasGlow!=0 ? linearColor(texture(subsurfaceMap,uv).rgb)*.25 : vec3(0);
    vec3 back=hasBacklight!=0 ? albedo*linearColor(texture(backlightMap,uv).rgb)*(.15*max(dot(-n,l),0)) : vec3(0);
    pixel=vec4(displayColor(albedo*(.2+.7*lit)+highlight+reflectedLight+scatter+glow+back+linearColor(emissiveColor)*emissiveMultiplier),alphaBlend!=0 ? coverage : 1);
}
