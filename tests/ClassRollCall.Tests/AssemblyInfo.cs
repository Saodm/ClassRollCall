using System.Reflection;

// The database tests use real SQLite files and clear the global connection pool during
// cleanup, so run test classes sequentially to keep results deterministic.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

[assembly: AssemblyMetadata("Project", "ClassRollCall.Tests")]
