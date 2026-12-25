using UniVRM10;

namespace DesktopBoni.Character
{
    public sealed class ExpressionCapability
    {
        public ExpressionKey Key { get; }
        public string Name { get; }
        public bool Custom { get; }
        public bool Binary { get; }
        public int MorphBindings { get; }
        public int MaterialBindings { get; }
        public bool Available => MorphBindings + MaterialBindings > 0;
        public string Label { get; }

        public ExpressionCapability(ExpressionKey key, bool custom, bool binary, int morphs, int materials)
        {
            Key = key; Name = key.ToString(); Custom = custom; Binary = binary;
            MorphBindings = morphs; MaterialBindings = materials;
            Label = Name + (custom ? " · personalizada" : " · predefinida") + (Available ? "" : " · sin vínculos efectivos");
        }
    }
}
