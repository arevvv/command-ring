using System;
using System.Runtime.Serialization;

namespace CommandRing
{
    [DataContract]
    internal sealed class RingAppearance
    {
        internal const int MinSize=80,MaxSize=150;
        internal const int MinCorner=0,MaxCorner=12;
        internal const int MinGap=50,MaxGap=180;
        internal const int MinOpacity=80,MaxOpacity=100;
        [DataMember] public int SizePercent=100;
        [DataMember] public int CornerRadius=0;
        [DataMember] public int GapPercent=100;
        [DataMember] public int OpacityPercent=100;

        internal static RingAppearance Defaults()=>new RingAppearance();
        internal RingAppearance Copy()=>new RingAppearance {SizePercent=SizePercent, CornerRadius=CornerRadius,
            GapPercent=GapPercent, OpacityPercent=OpacityPercent};
        [OnDeserializing] void OnDeserializing(StreamingContext context)
        {SizePercent=100;CornerRadius=0;GapPercent=100;OpacityPercent=100;}
        internal bool IsValid=>SizePercent>=MinSize && SizePercent<=MaxSize &&
            CornerRadius>=MinCorner && CornerRadius<=MaxCorner && GapPercent>=MinGap && GapPercent<=MaxGap &&
            OpacityPercent>=MinOpacity && OpacityPercent<=MaxOpacity;
    }
}
