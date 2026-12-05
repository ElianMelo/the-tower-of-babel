Shader "TowerOfBabel/Interior/Aquarium Kelp"
{
    // The aquaria's giant kelp (FishTankKelp.cs grows the mesh). Underwater motion in the vertex stage: the whole
    // plant sways slowly in the current, heavier toward its crown; each blade carries a travelling wave from its
    // float to its tip and its frilled edges ripple faster, and the wave's slope tilts the normal so the sheen
    // rolls along the blade. Shading: wet, cupped olive-to-lime blades with a pale midrib, chevron veins, blistered
    // tone, sunlit thin edges and golden-brown tips on the older lower blades; sunlight shines through the blades,
    // gas floats glow amber, and the water's moving caustic net plays over everything from above.
    // Vertex data: colour R part (0 blade, .5 stipe, 1 float), G tone, B age, A height up the stipe; UV0 blade
    // across/along; UV1 plant phase, blade flex (root 0, tip 1), blade seed, plant height (m); tangent the blade axis.
    Properties
    {
        [Header(Colour)]
        _BladeDeep("Blade base", Color)=(.07,.36,.12,1)
        _BladeLight("Blade crown", Color)=(.52,.85,.25,1)
        _BladeEdge("Thin edge", Color)=(.78,.93,.38,1)
        _MidribColor("Midrib", Color)=(.84,.92,.5,1)
        _TipColor("Old tips", Color)=(.66,.5,.18,1)
        _StipeColor("Stipe", Color)=(.2,.34,.1,1)
        _FloatColor("Gas float", Color)=(.86,.64,.2,1)
        _VeinCount("Veins per blade", Range(4,60))=26
        [Header(Light)]
        _Smoothness("Wet sheen", Range(0,1))=.5
        _SubsurfaceColor("Scatter colour", Color)=(.6,1,.4,1)
        _SubsurfaceWrap("Scatter wrap", Range(0,1))=.5
        _TranslucencyColor("Back-lit colour", Color)=(.75,1,.4,1)
        _TranslucencyStrength("Back-lit strength", Range(0,4))=1.6
        _CausticTex("Caustics (Crest)", 2D)="black"{}
        _CausticStrength("Caustic net", Range(0,4))=1.4
        _CausticTile("Caustic tile (m)", Float)=2.2
        _WaterLine("Water line (object m)", Float)=4.82
        [Header(Motion)]
        _Current("Current direction (object)", Vector)=(1,0,.25,0)
        _SwayAmount("Plant sway (m at the crown)", Range(0,.4))=.1
        _SwaySpeed("Plant sway speed", Range(0,3))=.55
        _FlutterAmount("Blade wave (m)", Range(0,.15))=.045
        _FlutterSpeed("Blade wave speed", Range(0,6))=1.9
        _RippleAmount("Edge ripple (m)", Range(0,.05))=.012
        _KelpTime("Preview time; -1 uses game time", Float)=-1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BladeDeep,_BladeLight,_BladeEdge,_MidribColor,_TipColor,_StipeColor,_FloatColor;
            half4 _SubsurfaceColor,_TranslucencyColor;
            float4 _Current,_CausticTex_ST;
            half _VeinCount,_Smoothness,_SubsurfaceWrap,_TranslucencyStrength,_CausticStrength;
            float _CausticTile,_WaterLine,_SwayAmount,_SwaySpeed,_FlutterAmount,_FlutterSpeed,_RippleAmount,_KelpTime;
        CBUFFER_END
        TEXTURE2D(_CausticTex); SAMPLER(sampler_CausticTex);

        struct Attributes
        {
            float4 positionOS:POSITION;
            float3 normalOS:NORMAL;
            float4 tangentOS:TANGENT;
            half4 color:COLOR;
            float2 uv0:TEXCOORD0;
            float4 uv1:TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS:SV_POSITION;
            float3 positionWS:TEXCOORD0;
            half3 normalWS:TEXCOORD1;
            float4 blade:TEXCOORD2;      // across, along, seed, flex
            half4 color:TEXCOORD3;       // part, tone, age, height
            float heightOS:TEXCOORD4;
            half fog:TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float KelpTime()
        {
            // Neighbouring tanks share a clock; their origin offsets them so they never sway in step.
            float3 origin=TransformObjectToWorld(float3(0,0,0));
            float offset=frac(sin(dot(origin.xz,float2(12.9898,78.233)))*43758.5453)*40;
            return (_KelpTime>=0 ? _KelpTime : _Time.y)+offset;
        }

        // Moves a vertex with the water and returns its object-space position and normal.
        void KelpMotion(Attributes input,out float3 position,out float3 normal)
        {
            float time=KelpTime();
            half part=input.color.r;
            float h=input.color.a;
            float phase=input.uv1.x, flex=input.uv1.y, seed=input.uv1.z, plantHeight=max(input.uv1.w,.3);
            float3 current=normalize(_Current.xyz+float3(1e-4,0,0));
            float3 across=normalize(cross(float3(0,1,0),current));

            // The plant: two slow modes in the current and a gentler one across it, growing toward the crown.
            float w=_SwaySpeed*time;
            float reach=pow(saturate(h),1.6)*_SwayAmount*saturate(plantHeight/2.6+.25);
            float3 sway=current*(sin(w+phase+h*1.7)*.72+sin(w*1.73+phase*1.9+h*3.1)*.28+.18)*reach
                       +across*(cos(w*.81+phase*1.3+h*2.2)*.55)*reach;
            // A swaying stipe does not stretch: its crown dips a little as it leans.
            sway.y-=dot(sway.xz,sway.xz)/(2*max(plantHeight*h,.25));

            // The blades: a wave runs from the float to the tip; the frilled edges ripple faster.
            half blade=1-step(.25,part);
            float across01=input.uv0.x;
            float waveArg=time*_FlutterSpeed-flex*6+seed*6.283;
            float amp=_FlutterAmount*pow(saturate(flex),1.3)*blade;
            float ripple=sin(time*_FlutterSpeed*1.7-flex*14+across01*2.5+seed*11)*_RippleAmount*across01*across01*sqrt(saturate(flex))*blade;
            float stream=amp*.8*(.6+.4*sin(time*_FlutterSpeed*.37+seed*6.283));
            float3 n=normalize(input.normalOS);
            position=input.positionOS.xyz+sway+n*(sin(waveArg)*amp+ripple)+current*stream;
            // The wave's slope along the blade tilts the normal so highlights roll down the blade.
            float slope=-cos(waveArg)*6*amp/.45;
            normal=normalize(n-input.tangentOS.xyz*slope*blade);
        }

        Varyings Vert(Attributes input)
        {
            Varyings o=(Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 position,normal;
            KelpMotion(input,position,normal);
            o.positionWS=TransformObjectToWorld(position);
            o.normalWS=TransformObjectToWorldNormal(normal);
            o.positionCS=TransformWorldToHClip(o.positionWS);
            o.blade=float4(input.uv0,input.uv1.z,input.uv1.y);
            o.color=input.color;
            o.heightOS=position.y;
            o.fog=ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #include "Aero/AeroSubsurface.hlsl"
            #include "Aero/AeroTranslucency.hlsl"
            #include "Aero/AeroCaustics.hlsl"

            float KelpHash(float2 p){ p=frac(p*float2(.1031,.1030)); p+=dot(p,p.yx+33.33); return frac((p.x+p.y)*p.x); }
            float KelpNoise(float2 p)
            {
                float2 c=floor(p),f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(KelpHash(c),KelpHash(c+float2(1,0)),f.x),lerp(KelpHash(c+float2(0,1)),KelpHash(c+float2(1,1)),f.x),f.y);
            }

            half3 KelpAmbient(half3 n)
            {
                half3 sh=SampleSH(n);
                if(max(sh.r,max(sh.g,sh.b))>.0001h) return sh;
                return n.y>0 ? lerp(unity_AmbientEquator.rgb,unity_AmbientSky.rgb,n.y) : lerp(unity_AmbientEquator.rgb,unity_AmbientGround.rgb,-n.y);
            }

            // Thin living tissue: a wrapped, tinted terminator and light shining through from behind.
            half3 KelpLight(Light light,half3 n,half3 v,half3 albedo,half thin)
            {
                half NdotL=dot(n,light.direction);
                half3 radiance=light.color*light.distanceAttenuation*AeroSubsurfaceShadow(light.shadowAttenuation,_SubsurfaceWrap);
                half3 wrapped=AeroSubsurfaceDiffuse(NdotL,_SubsurfaceColor.rgb,_SubsurfaceWrap,.25)-saturate(NdotL);
                half3 color=albedo*max(wrapped,0)*radiance;
                color+=AeroTranslucentLight(n,v,light.direction,light.color,light.distanceAttenuation*lerp(light.shadowAttenuation,1,.45),
                    albedo*_TranslucencyColor.rgb,.35,3,1-thin,_TranslucencyStrength);
                return color;
            }

            half4 Frag(Varyings input,FRONT_FACE_TYPE facing:FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half part=input.color.r, tone=input.color.g, age=input.color.b, height=input.color.a;
                float u=input.blade.x, along=input.blade.y, seed=input.blade.z;
                half isBlade=1-step(.25,part), isFloat=step(.75,part), isStipe=(1-isBlade)*(1-isFloat);
                half edge=abs(u);

                // ---- albedo
                half3 bladeColor=lerp(_BladeDeep.rgb,_BladeLight.rgb,saturate(along*.75+height*.35+(tone-.5)*.3));
                // Thin edges let more light through and read paler and yellower.
                bladeColor=lerp(bladeColor,_BladeEdge.rgb,smoothstep(.55,1,edge)*.5);
                // A pale, raised midrib fading toward the tip.
                half rib=exp(-(u*u)/(.0049))*smoothstep(.02,.14,along)*(1-along*.55);
                bladeColor=lerp(bladeColor,_MidribColor.rgb,rib*.55);
                // Chevron veins sweeping out and up from the midrib.
                half veinPhase=along*_VeinCount-edge*1.4+seed*3;
                half vein=pow(saturate(cos(veinPhase*6.2832)*.5+.5),12)*smoothstep(.08,.35,edge)*(1-rib);
                bladeColor*=1-vein*.16;
                // Blistered surface: patchy tone like real laminae.
                half blister=KelpNoise(float2(u*3.2+seed*17,along*22+seed*9))*.6+KelpNoise(float2(u*9+seed*5,along*70))*.4;
                bladeColor*=lerp(.84,1.1,blister);
                // Older lower blades brown and fray toward the tip.
                bladeColor=lerp(bladeColor,_TipColor.rgb,age*smoothstep(.62,1,along)*.75);

                half3 stipeColor=_StipeColor.rgb*lerp(.75,1.25,height)*lerp(.9,1.08,KelpNoise(float2(u*24,along*60)));
                half3 floatColor=_FloatColor.rgb*lerp(.85,1.1,tone);
                half3 albedo=bladeColor*isBlade+stipeColor*isStipe+floatColor*isFloat;
                // Down in the forest less light arrives: darker toward the sand.
                half occlusion=lerp(.5,1,smoothstep(0,.3,height));

                // ---- lighting
                half3 n=normalize(input.normalWS);
                half3 v=GetWorldSpaceNormalizeViewDir(input.positionWS);
                // Blades are single surfaces: light the side facing the camera.
                n=IS_FRONT_VFACE(facing,true,false) ? n : -n;
                half thin=isBlade*lerp(.85,1,smoothstep(.4,1,edge))+isFloat*.55;
                half smoothness=_Smoothness*lerp(1,1.4,isFloat)*lerp(1,.45,isStipe);

                InputData data=(InputData)0;
                data.positionWS=input.positionWS; data.normalWS=n; data.viewDirectionWS=v;
                data.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                data.bakedGI=KelpAmbient(n)*occlusion; data.shadowMask=half4(1,1,1,1);
                data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                data.vertexLighting=VertexLighting(input.positionWS,n);
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=albedo; surface.alpha=1; surface.occlusion=occlusion;
                surface.smoothness=saturate(smoothness); surface.specular=half3(.035,.045,.035);
                surface.normalTS=half3(0,0,1);
                half4 color=UniversalFragmentPBR(data,surface);

                Light sun=GetMainLight(data.shadowCoord);
                color.rgb+=KelpLight(sun,n,v,albedo,thin);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint lightCount=GetAdditionalLightsCount();
                    for(uint i=0;i<lightCount;i++)
                        color.rgb+=KelpLight(GetAdditionalLight(i,input.positionWS,half4(1,1,1,1)),n,v,albedo,thin);
                #endif
                // Sky light filtering down through the canopy, seen through the blades, and the green light the
                // forest scatters into the water around itself, which keeps shaded blades green rather than grey.
                color.rgb+=KelpAmbient(-n)*albedo*_TranslucencyColor.rgb*_TranslucencyStrength*.22*thin;
                color.rgb+=albedo*_SubsurfaceColor.rgb*KelpAmbient(half3(0,1,0))*.28*occlusion;

                // The water's caustic net, focused near the surface and blurring with depth; strongest on faces
                // turned up to the light and through thin blades.
                float depth=max(_WaterLine-input.heightOS,0);
                float2 shift=AeroCausticShift(sun.direction,depth);
                float lod=AeroCausticLod(depth,length(GetCameraPositionWS()-input.positionWS),.8,2.2,0);
                half3 net=AeroCrestCaustics(TEXTURE2D_ARGS(_CausticTex,sampler_CausticTex),input.positionWS.xz+shift,_Time.y,_CausticTile,lod);
                half caustic=AeroCausticBrightness(net)*saturate(.35+.65*saturate(dot(n,sun.direction))+thin*.3)*saturate(1-depth*.18);
                color.rgb+=albedo*sun.color*caustic*_CausticStrength*lerp(sun.shadowAttenuation,1,.5);

                // A soft amber glow inside the gas floats.
                color.rgb+=_FloatColor.rgb*isFloat*(.12+.35*pow(1-saturate(dot(n,v)),2))*KelpAmbient(half3(0,1,0));

                color.rgb=MixFog(color.rgb,input.fog);
                return half4(color.rgb,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings ShadowVert(Attributes input)
            {
                Varyings o=Vert(input);
                float3 lightDirection=_LightDirection;
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    lightDirection=normalize(_LightPosition-o.positionWS);
                #endif
                o.positionCS=TransformWorldToHClip(ApplyShadowBias(o.positionWS,o.normalWS,lightDirection));
                #if UNITY_REVERSED_Z
                    o.positionCS.z=min(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z=max(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 DepthFrag(Varyings input):SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            half4 DepthFrag(Varyings input):SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 NormalFrag(Varyings input,FRONT_FACE_TYPE facing:FRONT_FACE_SEMANTIC):SV_Target
            {
                float3 normal=normalize(input.normalWS)*(IS_FRONT_VFACE(facing,true,false)?1:-1);
                #if defined(_GBUFFER_NORMALS_OCT)
                    return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(normal)*.5+.5)),0);
                #else
                    return half4(normal,0);
                #endif
            }
            ENDHLSL
        }
    }
}
