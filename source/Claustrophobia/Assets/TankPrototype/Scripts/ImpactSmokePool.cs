using UnityEngine;

[DisallowMultipleComponent]
public sealed class ImpactSmokePool : MonoBehaviour
{
	private const int PoolSize = 15;

	[SerializeField] private ParticleSystem prefab;

	private readonly ParticleSystem[] effects = new ParticleSystem[PoolSize];
	private int activeCount;

	private void Awake()
	{
		if (prefab == null) return;

		for (int i = 0; i < effects.Length; i++)
		{
			ParticleSystem effect = Instantiate(prefab, transform, false);
			effect.gameObject.SetActive(false);
			effects[i] = effect;
		}
	}

	internal void Play(Vector3 point)
	{
		if (!isActiveAndEnabled || prefab == null) return;

		foreach (ParticleSystem effect in effects)
		{
			if (effect.gameObject.activeSelf) continue;

			effect.transform.position = point;
			effect.gameObject.SetActive(true);
			effect.Play(true);
			activeCount++;
			return;
		}

		ExpandPool();
	}

	private void Update()
	{
		if (activeCount == 0) return;

		foreach (ParticleSystem effect in effects)
		{
			if (!effect.gameObject.activeSelf || effect.IsAlive(true)) continue;

			effect.gameObject.SetActive(false);
			activeCount--;
		}
	}

	private void ExpandPool()
	{
	}
}
