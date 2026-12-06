namespace REPL.Tests;

/// <summary>Tests that build Release outputs (packing the SDK, building tools.sln) share REPL.Attributes' obj/bin, so they must not run concurrently.</summary>
[CollectionDefinition("ReleaseBuilds")]
public sealed class ReleaseBuildsCollection;
