Shader "Hidden/Tank/Ping Outline"
{
	Properties
	{
		_Tint ("Tint", Color) = (1, .64, .4, 1)
		_Width ("Width in pixels", Float) = 5
		_BlockedOpacity ("Occluded opacity", Float) = .9
	}
	SubShader
	{
		Tags { "RenderPipeline"="UniversalPipeline" }

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
		#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

		CBUFFER_START(UnityPerMaterial)
		float4 _Tint;
		float _Width;
		float _BlockedOpacity;
		CBUFFER_END

		half4 SampleMask(float2 uv)
		{
			return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
		}

		half2 WidenMask(float2 uv, float2 axis, half2 mask)
		{
			int radius = clamp((int)round(_Width), 1, 6);
			for (int i = 1; i <= radius; i++)
			{
				float2 offset = axis * i;
				mask = max(mask, SampleMask(uv + offset).rg);
				mask = max(mask, SampleMask(uv - offset).rg);
			}
			return mask;
		}
		ENDHLSL

		Pass
		{
			Name "Silhouette"
			Cull Back
			ZWrite On
			ZTest LEqual
			HLSLPROGRAM
			#pragma vertex MaskVertex
			#pragma fragment MaskFragment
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
			Name "Widen Horizontal"
			Cull Off
			ZWrite Off
			ZTest Always
			HLSLPROGRAM
			#pragma target 3.5
			#pragma vertex Vert
			#pragma fragment HorizontalFragment

			half4 HorizontalFragment(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				float2 uv = input.texcoord;
				half2 original = SampleMask(uv).rg;
				half2 widened = WidenMask(uv, float2(_BlitTexture_TexelSize.x, 0), original);
				// Keep the original coverage in B so the final pass only draws the rim.
				return half4(widened, original.r, 0);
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
			#pragma target 3.5
			#pragma vertex Vert
			#pragma fragment OutlineFragment

			half4 OutlineFragment(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				float2 uv = input.texcoord;
				half4 centre = SampleMask(uv);
				if (centre.b > .5) return 0;

				half2 mask = WidenMask(uv, float2(0, _BlitTexture_TexelSize.y), centre.rg);
				return half4(_Tint.rgb, _Tint.a * mask.r * lerp(_BlockedOpacity, 1, mask.g));
			}
			ENDHLSL
		}
	}
}
