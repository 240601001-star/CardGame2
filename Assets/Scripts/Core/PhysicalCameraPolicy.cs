namespace CardGame.Core
{
    /// <summary>Deterministic device selection, independent of permissions and detection rules.</summary>
    public static class PhysicalCameraPolicy
    {
        public static bool IsQuarterTurn(int angle)=>((angle%180)+180)%180==90;
        public static int Select(string[] names,bool[] frontFacing,string requested,bool preferRear)
        {
            if(names==null||frontFacing==null||names.Length==0||names.Length!=frontFacing.Length)return -1;
            if(!string.IsNullOrEmpty(requested)){for(int i=0;i<names.Length;i++)if(names[i]==requested)return i;return -1;}
            if(preferRear)for(int i=0;i<names.Length;i++)if(!frontFacing[i])return i;
            return 0;
        }
    }
}
