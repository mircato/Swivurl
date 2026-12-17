namespace Swivurl.Core.Tests;

/// <summary>Tests that change or depend on this process's environment variables run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironment
{
    public const string Name = "Process environment";
}
