Shader "Hidden/Tank/Ping Outline"
{
	Properties
	{
		_Tint ("Tint", Color) = (1, .64, .4, 1)
		_Width ("Width in pixels", Float) = 3
		_BlockedOpacity ("Occluded opacity", Float) = .62
	}
	SubShader
	{
		Tags { "RenderPipeline"="UniversalPipeline" }

		Pass
		{
			Name "Silhouette"
			Cull Back
			ZWrite On
			ZTest LEqual
			HLSLPROGRAM
			#pragma vertex MaskVertex
			#pragma fragment MaskFragment
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

			float4 MaskVertex(float3 positionOS : POSITION) : SV_POSITION
			{
				return TransformObjectToHClip(positionOS);
			}

			half2 MaskFragment(float4 positionCS : SV_POSITION) : SV_Target
			{
				float sceneDepth = LoadSceneDepth(uint2(positionCS.xy));
				float sceneEyeDepth = LinearEyeDepth(sceneDepth, _ZBufferParams);
				float tankEyeDepth = LinearEyeDepth(positionCS.z, _ZBufferParams);
				if (unity_OrthoParams.w > .5)
				{
					sceneEyeDepth = LinearDepthToEyeDepth(sceneDepth);
					tankEyeDepth = LinearDepthToEyeDepth(positionCS.z);
				}
				return half2(1, step(tankEyeDepth, sceneEyeDepth + .06));
			}
			ENDHLSL
		}

		Pass
		{
			Name "Outline"
			Cull Off
			ZWrite Off
			ZTest Always
			Blend SrcAlpha OneMinusSrcAlpha, Zero One
			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment OutlineFragment
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

			CBUFFER_START(UnityPerMaterial)
			float4 _Tint;
			float _Width;
			float _BlockedOpacity;
			CBUFFER_END

			half2 SampleMask(float2 uv)
			{
				return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).rg;
			}

			half4 OutlineFragment(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				float2 uv = input.texcoord;
				if (SampleMask(uv).r > .5) return 0;

				float2 size = _Width * _BlitTexture_TexelSize.xy;
				float2 diagonal = size * .7071;
				half2 mask = max(SampleMask(uv + float2(size.x, 0)), SampleMask(uv - float2(size.x, 0)));
				mask = max(mask, SampleMask(uv + float2(0, size.y)));
				mask = max(mask, SampleMask(uv - float2(0, size.y)));
				mask = max(mask, SampleMask(uv + diagonal));
				mask = max(mask, SampleMask(uv - diagonal));
				mask = max(mask, SampleMask(uv + float2(diagonal.x, -diagonal.y)));
				mask = max(mask, SampleMask(uv + float2(-diagonal.x, diagonal.y)));
				return half4(_Tint.rgb, _Tint.a * mask.r * lerp(_BlockedOpacity, 1, mask.g));
			}
			ENDHLSL
		}
	}
}
