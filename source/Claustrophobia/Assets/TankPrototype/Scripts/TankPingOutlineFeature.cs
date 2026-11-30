using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class TankPingOutlineFeature : ScriptableRendererFeature
{
	[SerializeField] private Shader shader;
	[SerializeField] private Color tint = new(1f, .64f, .4f);
	[SerializeField, Range(1f, 6f)] private float width = 5f;
	[SerializeField, Range(0f, 1f)] private float blockedOpacity = .9f;

	private Material material;
	private OutlinePass pass;

	public override void Create()
	{
		CoreUtils.Destroy(material);
		material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
		pass = null;
		if (material == null) return;

		material.SetColor("_Tint", tint);
		material.SetFloat("_Width", width);
		material.SetFloat("_BlockedOpacity", blockedOpacity);
		pass = new OutlinePass(material);
	}

	public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
	{
		Camera camera = renderingData.cameraData.camera;
		if (pass != null && MonitorPing.TryGetOutline(camera, out TankTarget target)
			&& pass.IsInView(camera, target.OutlineMeshes))
			renderer.EnqueuePass(pass);
	}

	protected override void Dispose(bool disposing)
	{
		CoreUtils.Destroy(material);
		material = null;
		pass = null;
	}

	private sealed class OutlinePass : ScriptableRenderPass
	{
		private sealed class MaskData
		{
			internal TankTarget.OutlineMesh[] Meshes;
			internal Material Material;
		}

		private sealed class BlitData
		{
			internal TextureHandle Source;
			internal Material Material;
			internal int ShaderPass;
		}

		private static readonly Vector4 scaleBias = new(1f, 1f, 0f, 0f);
		private readonly Plane[] frustum = new Plane[6];
		private readonly Material material;

		internal OutlinePass(Material material)
		{
			this.material = material;
			renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
			ConfigureInput(ScriptableRenderPassInput.Depth);
		}

		internal bool IsInView(Camera camera, TankTarget.OutlineMesh[] meshes)
		{
			GeometryUtility.CalculateFrustumPlanes(camera, frustum);
			foreach (TankTarget.OutlineMesh mesh in meshes)
				if (CanDraw(mesh.Renderer) && GeometryUtility.TestPlanesAABB(frustum, mesh.Renderer.bounds)) return true;
			return false;
		}

		public override void RecordRenderGraph(RenderGraph graph, ContextContainer context)
		{
			var camera = context.Get<UniversalCameraData>();
			var resources = context.Get<UniversalResourceData>();
			if (!resources.cameraDepthTexture.IsValid() || !MonitorPing.TryGetOutline(camera.camera, out TankTarget target))
				return;

			TextureDesc desc = new(camera.cameraTargetDescriptor)
			{
				name = "Tank ping mask",
				format = GraphicsFormat.R8G8_UNorm,
				msaaSamples = MSAASamples.None,
				bindTextureMS = false,
				filterMode = FilterMode.Point,
				clearBuffer = true,
				clearColor = Color.clear
			};
			TextureHandle mask = graph.CreateTexture(desc);
			desc.name = "Tank ping depth";
			desc.format = GraphicsFormat.D32_SFloat;
			TextureHandle depth = graph.CreateTexture(desc);

			using (var builder = graph.AddRasterRenderPass<MaskData>("Tank ping silhouette", out var data))
			{
				data.Meshes = target.OutlineMeshes;
				data.Material = material;
				builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
				builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
				builder.SetRenderAttachmentDepth(depth, AccessFlags.Write);
				builder.SetRenderFunc(static (MaskData pass, RasterGraphContext ctx) =>
				{
					foreach (TankTarget.OutlineMesh mesh in pass.Meshes)
					{
						if (!CanDraw(mesh.Renderer)) continue;
						for (int subMesh = 0; subMesh < mesh.SubMeshes; subMesh++)
							ctx.cmd.DrawRenderer(mesh.Renderer, pass.Material, subMesh, 0);
					}
				});
			}

			desc.name = "Tank ping horizontal mask";
			desc.format = GraphicsFormat.R8G8B8A8_UNorm;
			desc.clearBuffer = false;
			TextureHandle horizontal = graph.CreateTexture(desc);
			BlitOutline(graph, "Tank ping horizontal dilation", mask, horizontal, 1, AccessFlags.WriteAll);
			BlitOutline(graph, "Tank ping outline", horizontal, resources.activeColorTexture, 2, AccessFlags.ReadWrite);
		}

		private void BlitOutline(RenderGraph graph, string name, TextureHandle source, TextureHandle destination,
			int shaderPass, AccessFlags access)
		{
			using var builder = graph.AddRasterRenderPass<BlitData>(name, out var data);
			data.Source = source;
			data.Material = material;
			data.ShaderPass = shaderPass;
			builder.UseTexture(source, AccessFlags.Read);
			builder.SetRenderAttachment(destination, 0, access);
			builder.SetRenderFunc(static (BlitData pass, RasterGraphContext ctx) =>
				Blitter.BlitTexture(ctx.cmd, (RTHandle)pass.Source, scaleBias, pass.Material, pass.ShaderPass));
		}

		private static bool CanDraw(MeshRenderer renderer) => renderer != null && renderer.enabled
			&& !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;
	}
}
