Shader "TowerOfBabel/Interior/Aquarium Far Water"
{
    // The far stand-in for an aquarium's glass, water, kelp and fish, drawn by the far tower over the tank's frame
    // and sand bed (FarRenderLayer). It is see-through: the deck and the tanks behind show through clear aqua water.
    // What lives in the tank is a baked image of the real kelp, fish and rocks (FishTankImpostor): a front view and
    // a side view side by side. The view ray is followed to where it crosses the tank's middle, and each view is
    // read there; the one facing the camera wins, so the forest keeps its place and some parallax as the camera
    // moves round the tank. The kelp sways gently, sinks into the water's tint with depth, and is lit by the deck.
    // On top come the glass's reflection and sun glint, a lamp-lit glow under the crown, a slow caustic shimmer and
    // the bright meniscus at the water line, with only glass above it. The inner back wall draws first (Cull Front)
    // as the far side of the water, then the front. Instance data comes from the far renderer (procedural:AeroFarSetup).
    // UV0 of the mesh: x how far (m) a view ray may run through the tank, y the water line's height in tank space.
    // _ImpostorMin/_ImpostorMax: the baked volume in tank space; w of each, where the side view starts and the front
    // view ends in the image's u.
    Properties
    {
        _ShallowColor("Water near the lamp", Color)=(.55,.92,1,1)
        _DeepColor("Water at the sand", Color)=(.12,.55,.72,1)
        _Clarity("Clarity (alpha of 1 m of water)", Range(0,1))=.3
        _GlassAlpha("Glass above the water", Range(0,1))=.05
        [NoScaleOffset] _Impostor("Baked kelp and fish (premultiplied)", 2D)="black"{}
        _ImpostorMin("Baked volume min (xyz), side view start (w)", Vector)=(-1,.7,-1,.5)
        _ImpostorMax("Baked volume max (xyz), front view end (w)", Vector)=(1,4.8,1,.5)
        _KelpOpacity("Kelp opacity", Range(0,1))=.95
        _KelpSway("Kelp sway (m)", Range(0,.1))=.03
        _Depth("Fade into the water per m", Range(0,2))=.35
        _Reflection("Glass reflection", Range(0,2))=.9
        _Specular("Sun glint", Range(0,8))=3
        _Shimmer("Caustic shimmer", Range(0,2))=.6
        _SandHeight("Sand (tank m)", Float)=.78
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor,_DeepColor;
            float4 _ImpostorMin,_ImpostorMax;
            half _Clarity,_GlassAlpha,_KelpOpacity,_KelpSway,_Depth,_Reflection,_Specular,_Shimmer;
            float _SandHeight;
        CBUFFER_END
        TEXTURE2D(_Impostor); SAMPLER(sampler_Impostor);
        #include "Aero/AeroFarInstancing.hlsl"
        struct Attributes
        {
            float4 positionOS:POSITION;
            float3 normalOS:NORMAL;
            float2 uv:TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS:SV_POSITION;
            float3 positionWS:TEXCOORD0;
            half3 normalWS:TEXCOORD1;
            float3 positionOS:TEXCOORD2;
            float3 viewOS:TEXCOORD3;
            float waterTop:TEXCOORD4;
            float reach:TEXCOORD6;
            half fog:TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings Vert(Attributes input)
        {
            Varyings o=(Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
            o.positionCS=p.positionCS; o.positionWS=p.positionWS;
            o.normalWS=TransformObjectToWorldNormal(input.normalOS);
            o.positionOS=input.positionOS.xyz;
            // The view ray in tank space (unnormalised: tank scale is 1).
            o.viewOS=TransformWorldToObject(GetCameraPositionWS())-input.positionOS.xyz;
            o.waterTop=input.uv.y; o.reach=max(input.uv.x,.5);
            o.fog=ComputeFogFactor(p.positionCS.z);
            return o;
        }

        float TankClock()
        {
            float3 origin=TransformObjectToWorld(float3(0,0,0));
            return _Time.y+frac(sin(dot(origin.xz,float2(12.9898,78.233)))*43758.5453)*40;
        }

        // One baked view, read where the ray crosses the plane through the tank's middle along that view.
        // along: the view's horizontal coordinate there (x for the front view, z for the side view), u0..u1 the
        // view's columns in the image, flip whether u runs against it.
        half4 ImpostorView(float along,float y,float lo,float hi,float u0,float u1,half flip,float time)
        {
            float3 vmin=_ImpostorMin.xyz,vmax=_ImpostorMax.xyz;
            float v=(y-vmin.y)/(vmax.y-vmin.y);
            // The crowns sway more than the holdfasts.
            along+=sin(time*.7+along*3.1+y*1.3)*_KelpSway*saturate(v*1.2);
            float s=(along-lo)/(hi-lo);
            s=flip>.5?1-s:s;
            // No branch round the read: it keeps its derivatives for the mip level.
            half inside=step(0,s)*step(s,1)*step(0,v)*step(v,1);
            return SAMPLE_TEXTURE2D(_Impostor,sampler_Impostor,float2(lerp(u0,u1,saturate(s)),saturate(v)))*inside;
        }

        // Kelp, fish and rocks behind the glass. Returns premultiplied colour and coverage.
        half4 Impostor(float3 entry,float3 into,float reach,float waterTop,float time,half3 light)
        {
            float3 vmin=_ImpostorMin.xyz,vmax=_ImpostorMax.xyz,mid=(vmin+vmax)*.5;
            float3 d=normalize(into);
            // The view facing the camera wins, with a short crossfade at the diagonals.
            float2 h=d.xz*d.xz;
            half front=smoothstep(.3,.7,h.y/max(h.x+h.y,1e-4));
            float tF=clamp((mid.z-entry.z)/(abs(d.z)>1e-3?d.z:1e-3),0,reach);
            float tS=clamp((mid.x-entry.x)/(abs(d.x)>1e-3?d.x:1e-3),0,reach);
            float3 pF=entry+d*tF,pS=entry+d*tS;
            half4 imp=0;
            imp+=front*ImpostorView(pF.x,pF.y,vmin.x,vmax.x,0,_ImpostorMax.w,0,time);
            imp+=(1-front)*ImpostorView(pS.z,pS.y,vmin.z,vmax.z,_ImpostorMin.w,1,1,time);
            // Lit by the deck, and sunk into the water's tint the deeper it stands.
            float t=lerp(tS,tF,front);
            float y=lerp(pS.y,pF.y,front);
            half3 deep=lerp(_DeepColor.rgb,_ShallowColor.rgb,saturate((y-_SandHeight)/max(waterTop-_SandHeight,.1)))*light;
            imp.rgb*=saturate(light*1.35);
            imp.rgb=lerp(imp.rgb,deep*imp.a,(1-exp(-t*_Depth))*.7);
            return imp*_KelpOpacity;
        }

        half4 Shade(Varyings input,half backWall)
        {
            float time=TankClock();
            float3 view=normalize(input.viewOS);
            float3 into=-view;
            float waterTop=input.waterTop;
            float y=input.positionOS.y;
            half3 n=normalize(input.normalWS);
            half3 viewWS=GetWorldSpaceNormalizeViewDir(input.positionWS);
            Light sun=GetMainLight();
            half3 ambient=max(SampleSH(half3(0,1,0)),half3(.35,.4,.45));
            half3 light=ambient+sun.color*.35;

            half under=step(y,waterTop);
            half height01=saturate((y-_SandHeight)/max(waterTop-_SandHeight,.1));
            // The water itself: deeper teal toward the sand, bright under the crown lamp.
            half3 water=lerp(_DeepColor.rgb,_ShallowColor.rgb,height01)*light;
            water+=_ShallowColor.rgb*smoothstep(.75,1,height01)*.35;
            // Grazing views look through more water.
            half facing=saturate(abs(dot(n,viewWS)));
            half waterAlpha=saturate(_Clarity*lerp(1.8,1,facing)*(backWall>.5?1.25:1));

            // Kelp, fish and rocks seen through the front glass; the back wall only adds its water.
            half4 kelp=backWall>.5 ? half4(0,0,0,0) : Impostor(input.positionOS,into,input.reach,waterTop,time,light);
            kelp*=under;

            // A slow caustic shimmer from the lamp, strongest near the surface.
            float2 sp=input.positionOS.xz*3.1+input.positionOS.y*.7;
            half shimmer=pow(saturate(sin(sp.x+time*.9)*sin(sp.y*1.3-time*.7)*.5+.5),6)*smoothstep(.4,1,height01)*_Shimmer*under;

            half3 color=water*(1-kelp.a)+kelp.rgb+shimmer*_ShallowColor.rgb*light;
            half alpha=saturate(lerp(waterAlpha,1,kelp.a*.95));

            // Above the water there is only glass; the meniscus is a bright line at the water's edge.
            half meniscus=exp(-pow((y-waterTop)/.018,2));
            color=lerp(half3(.9,.97,1)*light*.4,color,under);
            alpha=lerp(_GlassAlpha,alpha,under);
            color+=half3(.85,1,1)*light*meniscus*.9;
            alpha=max(alpha,meniscus*.7);

            half3 premultiplied=color*alpha;
            if(backWall<.5)
            {
                // The front glass: reflections and a sun glint add light without hiding what is behind.
                half f0=.04;
                half fresnel=f0+(1-f0)*pow(1-facing,5);
                half3 reflected=GlossyEnvironmentReflection(reflect(-viewWS,n),input.positionWS,.04h,1);
                half3 h=SafeNormalize(sun.direction+viewWS);
                half glint=pow(saturate(dot(n,h)),600)*_Specular;
                premultiplied+=reflected*fresnel*_Reflection+sun.color*glint;
                alpha=saturate(alpha+fresnel*.35);
            }
            premultiplied=MixFogColor(premultiplied,unity_FogColor.rgb*alpha,input.fog);
            return half4(premultiplied,alpha);
        }
        ENDHLSL

        Pass
        {
            Name "FarWaterBack"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Front
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragBack
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:AeroFarSetup
            #pragma multi_compile_fog
            half4 FragBack(Varyings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return Shade(input,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "FarWaterFront"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragFront
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:AeroFarSetup
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            half4 FragFront(Varyings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return Shade(input,0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
