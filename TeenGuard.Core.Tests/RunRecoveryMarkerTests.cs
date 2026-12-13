using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Persistence;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class RunRecoveryMarkerTests
{
    private string _directory = null!;

    private string _path = null!;

    [TestInitialize]
    public void Initialize()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "TeenGuard.RecoveryMarkerTests",
            Guid.NewGuid().ToString("N"));

        _path = Path.Combine(
            _directory,
            "session-in-progress.dat");
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(
                _directory,
                recursive: true);
        }
    }

    [TestMethod]
    public void FirstStartup_CreatesMarker()
    {
        bool incomplete =
            RunRecoveryMarker.Begin(_path);

        Assert.IsFalse(incomplete);

        Assert.IsTrue(File.Exists(_path));
    }

    [TestMethod]
    public void ExistingMarker_ReportsIncompleteSession()
    {
        RunRecoveryMarker.Begin(_path);

        bool incomplete =
            RunRecoveryMarker.Begin(_path);

        Assert.IsTrue(incomplete);
    }

    [TestMethod]
    public void CompletedSession_NextStartupIsClean()
    {
        RunRecoveryMarker.Begin(_path);

        RunRecoveryMarker.Complete(_path);

        Assert.IsFalse(File.Exists(_path));

        Assert.IsFalse(
            RunRecoveryMarker.Begin(_path));
    }
}