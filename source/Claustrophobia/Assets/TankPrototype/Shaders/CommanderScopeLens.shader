Shader "Tank/Commander Scope Lens"
{
	Properties
	{
		[MainTexture] _BaseMap ("Texture", 2D) = "white" {}
		[MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
	}

	SubShader
	{
		// Draw before the outline, outside URP's deferred opaque stencil override.
		Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-1" "RenderType"="Opaque" }

		Pass
		{
			Name "Lens"
			Tags { "LightMode"="UniversalForwardOnly" }
			Cull Back
			ZWrite On
			ZTest LEqual

			Stencil
			{
				Ref 8
				WriteMask 8
				Comp Always
				Pass Replace
			}

			HLSLPROGRAM
			#pragma vertex UnlitPassVertex
			#pragma fragment UnlitPassFragment
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitForwardPass.hlsl"
			ENDHLSL
		}
	}
}
