internal abstract class MissionRule
{
	internal abstract MissionProgress Begin();
	internal abstract int[] GetConditions(int step);
	internal abstract void Sample();
	internal abstract MissionProgress Check(int condition, in MissionProgress progress);
}
