namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// Groups of common MMD morph names, used by the preset buttons. Only names that exist on the mesh are added.
    /// </summary>
    internal static class MMDShapeNames
    {
        public sealed class Preset
        {
            public readonly string Label;
            public readonly bool ShowSide;
            public readonly string[] Names;

            public Preset(string label, bool showSide, params string[] names)
            {
                Label = label;
                ShowSide = showSide;
                Names = names;
            }
        }

        public static readonly Preset[] Presets =
        {
            new Preset("目を閉じる系", false, "まばたき", "笑い", "はぅ", "なごみ", "なごみω"),
            new Preset("ウィンク系", true, "ウィンク", "ウィンク２", "ウィンク2"),
            new Preset("ウィンク右系", true, "ウィンク右", "ｳｨﾝｸ２右", "ウィンク２右", "ウィンク2右"),
            new Preset("口", false,"あ", "い", "う", "え", "お", "ん", "あ２", "∧", "▲", "□", "ω", "ω□", "ワ",
                "にやり", "にやり２", "にっこり", "ぺろっ", "てへぺろ", "てへぺろ２", "口角上げ", "口角下げ", "口横広げ")
        };
    }
}
