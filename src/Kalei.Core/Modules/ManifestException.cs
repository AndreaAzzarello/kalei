namespace Kalei.Core.Modules;

/// <summary>A manifest was refused. The message names the rule that failed, never the input (it could hold a path, S10).</summary>
public sealed class ManifestException(string rule) : Exception(rule);
