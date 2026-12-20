#if PROP_BENCHMARK
using System;
using System.Linq;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Globalization;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class PropBenchmark : MonoBehaviour
{
	private string directory, peer, room;
	private readonly double[] times = new double[65000];
	private readonly bool[] focus = new bool[65000];
	private StreetProp[] props;
	private TankCrewRegistry crew;
	private NetworkRunner runner;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Init()
	{
		var args = Environment.GetCommandLineArgs();
		int first = Array.IndexOf(args,"-propBenchmark");
		if (first < 0 || first + 3 >= args.Length) return;
		var test = new GameObject("Prop benchmark").AddComponent<PropBenchmark>();
		DontDestroyOnLoad(test);
		test.directory = args[first + 1];
		test.peer = args[first + 2];
		test.room = args[first + 3];
		test.StartCoroutine(test.Run());
	}

	private void Report(string stage)
	{
		var live=props.Where(p=>p!=null).ToArray();
		string state=string.Join(" ",stage,peer,DateTime.UtcNow.ToString("O"),Screen.width+"x"+Screen.height,
			SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType,"quality="+QualitySettings.GetQualityLevel(),"sync="+QualitySettings.vSyncCount,
			"cap="+Application.targetFrameRate,"focus="+Application.isFocused,"player="+runner.LocalPlayer,
			"peers="+runner.ActivePlayers.Count(),"driver="+crew.DriverPlayer,"gunner="+crew.GunnerPlayer,"cmd="+crew.CommanderPlayer,
			"props="+live.Length,"NT="+live.Count(p=>p.GetComponent<NetworkTransform>()!=null),
			"NO="+live.Count(p=>p.GetComponent<NetworkObject>()!=null && p.GetComponent<NetworkObject>().IsValid),
			"kinematic="+live.Count(p=>p.GetComponent<Rigidbody>().isKinematic),
			"changed="+string.Join(",",live.Where(p=>Get<bool>(p,"changed")).Select(p=>p.name)),
			"movedDrums="+live.Count(p=>p.name=="oil-drum" && p.transform.position.y>90));
		Debug.Log("[BENCH] "+state);
		File.AppendAllText(Path.Combine(directory,peer+".txt"),state+"\n");
	}
	private IEnumerator Run()
	{
		Application.runInBackground=true;
		yield return null;
		typeof(LobbyInput).GetMethod("EnterGame", Flags).Invoke(FindAnyObjectByType<LobbyInput>(),new object[]{room,peer!="host","asia"});
		yield return Until(()=>SceneManager.GetActiveScene().name=="Carentan","Carentan");
		var link=FindAnyObjectByType<TankSceneLink>();
		crew=FindAnyObjectByType<TankCrewRegistry>();
		yield return Until(()=>link.IsReady && crew!=null && crew.Object!=null && crew.Object.IsValid,"Ready");
		runner=crew.Runner;
		props=FindObjectsByType<StreetProp>().OrderBy(p=>p.transform.position.x).ThenBy(p=>p.transform.position.z).ToArray();
		Require(runner.IsServer==(peer=="host"), "Role");
		Report("ready");
		Mark("ready");
		var go=Path.Combine(directory,"start");
		var quit=Path.Combine(directory,"close");
		while(!File.Exists(go))
		{
			if(File.Exists(quit)) { Application.Quit();yield break; }
			yield return new WaitForSecondsRealtime(.25f);
		}
		Report("start");
		Require(runner.ActivePlayers.Count()==3,"Three peers");
		yield return new WaitForSecondsRealtime(1f);
		int n=0;
		double start=Time.realtimeSinceStartupAsDouble;
		bool active=false;
		while(n<times.Length)
		{
			double t=Time.realtimeSinceStartupAsDouble-start;
			times[n]=t;
			focus[n++]=Application.isFocused;
			if(t>=40) break;
			if(!active && t>=20)
			{
				active=true;
				if(peer=="host") StartCoroutine(Impacts());
			}
			yield return null;
		}
		Report("end");
		using(var writer=new StreamWriter(Path.Combine(directory,peer+".csv")))
		{
			writer.WriteLine("time,focused");
			for(int i=0;i<n;i++) writer.WriteLine(times[i].ToString("F7",CultureInfo.InvariantCulture)+","+(focus[i]?1:0));
		}
		Mark("done");
		while(!File.Exists(quit))yield return new WaitForSecondsRealtime(.25f);
		if(peer=="host")yield return new WaitForSecondsRealtime(.7f);
		Application.Quit();
	}

	private IEnumerator Impacts()
	{
		var dummy=MakeTank();
		int row=0;
		foreach(var prefix in new[]{"crate-box-wooden","oil-drum","tree-lime","pole-electric","fence-stone","fence-demaged-stone"})
		{
			var p=props.First(x=>x!=null && x.name.StartsWith(prefix));
			yield return Strike(dummy,p,row==5?.8f:10f,row);
			++row;
		}
		Destroy(dummy.gameObject);
		foreach(var p in props)
		{
			if(p==null || !(p.name=="crate-box-wooden" || p.name=="oil-drum")) continue;
			var rb=p.GetComponent<Rigidbody>();
			if(rb.isKinematic)continue;
			rb.useGravity=false;
			rb.position=new Vector3(30,125,row++*5);
			rb.linearVelocity=Vector3.right*3;
			rb.angularVelocity=Vector3.forward*2;
			rb.WakeUp();
		}
	}
private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
	private static T Get<T>(object obj,string field)=>(T)obj.GetType().GetField(field,Flags).GetValue(obj);
	private Rigidbody MakeTank()
	{
		var obj=new GameObject("Test contact tank");
		var rb=obj.AddComponent<Rigidbody>();
		rb.mass=20000;
		rb.useGravity=false;
		rb.constraints=RigidbodyConstraints.FreezeRotation;
		obj.AddComponent<BoxCollider>().size=Vector3.one*.6f;
		obj.AddComponent<TankMotor>().enabled=false;
		return rb;
	}
	private IEnumerator Strike(Rigidbody tank,StreetProp p,float speed,int row)
	{
		Rigidbody rb=p.GetComponent<Rigidbody>();
		
		rb.useGravity=false;
		if(!rb.isKinematic){rb.linearVelocity=Vector3.zero;rb.angularVelocity=Vector3.zero;}
		rb.position=new Vector3(0,180,row*30);
		rb.rotation=Quaternion.identity;
		Physics.SyncTransforms();
				var dir=p.name.StartsWith("fence") ? Vector3.forward : Vector3.right;
		var col=p.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger).OrderBy(c=>Vector3.Dot(c.bounds.min,dir)).First();
		var center=p.name.StartsWith("pole") ? rb.position+Vector3.up*1.3f : col.bounds.center;
		var ray=new Ray(center-20*dir,dir);
		bool surface=col.Raycast(ray,out RaycastHit point,40);
		if(!surface)
		{
			for(int z=-4;z<=4 && !surface;z++)
			for(int y=-4;y<=4 && !surface;y++)
			{
				var offset=Vector3.Scale(col.bounds.extents,Vector3.up*(y*.2f)+(dir==Vector3.right?Vector3.forward:Vector3.right)*(z*.2f));
				surface=col.Raycast(new Ray(ray.origin+offset,dir),out point,40);
			}
		}
		Require(surface,p.name+" contact point found");
		tank.position=point.point-dir*.335f;
		tank.linearVelocity=dir*speed;
		yield return new WaitForSeconds(.18f);
		tank.linearVelocity=Vector3.zero;
		tank.position=Vector3.down*90;
		yield return new WaitForFixedUpdate();
		Debug.Log("[PROP TEST] struck "+p.name+" "+speed+"m/s changed="+Get<bool>(p,"changed"));
	}
	private IEnumerator Until(Func<bool> predicate, string message)
	{
		float end = Time.realtimeSinceStartup + 55f;
		while (!predicate())
		{
			if (Time.realtimeSinceStartup > end) Require(false, "Timeout: " + message);
			yield return null;
		}
		Debug.Log("[PROP TEST] " + peer + " " + message);
	}

	private void Require(bool value, string message)
	{
		if (!value)
		{
			File.WriteAllText(Path.Combine(directory, peer + ".failed"), message);
			throw new InvalidOperationException(message);
		}
		Debug.Log("[PROP TEST] " + peer + " " + message);
	}

	private void Mark(string phase) => File.WriteAllText(Path.Combine(directory, peer + "." + phase), phase);
}
#endif








