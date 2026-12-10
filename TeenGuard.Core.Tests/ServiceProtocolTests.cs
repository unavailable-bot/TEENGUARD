using System;
using System.IO;
using System.Buffers.Binary;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class ServiceProtocolTests
{
    [TestMethod]
    public void ValidDraft_NormalizesNames()
    {
        var draft = new SetupDraft(
            "  Parent  ",
            "  Child  ",
            true);

        SetupDraft normalized =
            draft.Normalize();

        Assert.AreEqual(
            "Parent",
            normalized.ParentDisplayName);

        Assert.AreEqual(
            "Child",
            normalized.ChildDisplayName);

        Assert.IsTrue(normalized.Confirmed);
    }

    [TestMethod]
    [DataRow("", "Child", true)]
    [DataRow("Parent", "", true)]
    [DataRow("Parent", "Child", false)]
    [DataRow("P", "Child", true)]
    public void InvalidDraft_ThrowsException(
        string parent,
        string child,
        bool confirmed)
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new SetupDraft(
                parent,
                child,
                confirmed)
                .Normalize());
    }

    [TestMethod]
    public async Task Request_RoundTrip()
    {
        using var stream = new MemoryStream();

        var request = new ServiceRequest(
            PipeProtocol.Version,
            ServiceCommands.SaveSetupDraft,
            new SetupDraft(
                "Parent",
                "Child",
                true));

        await PipeProtocol.WriteAsync(
            stream,
            request);

        stream.Position = 0;

        ServiceRequest received =
            await PipeProtocol
                .ReadAsync<ServiceRequest>(
                    stream);

        Assert.AreEqual(
            request,
            received);
    }

    [TestMethod]
    public async Task Response_RoundTrip()
    {
        using var stream = new MemoryStream();

        var response = new ServiceResponse(
            PipeProtocol.Version,
            true,
            "OK",
            true);

        await PipeProtocol.WriteAsync(
            stream,
            response);

        stream.Position = 0;

        ServiceResponse received =
            await PipeProtocol
                .ReadAsync<ServiceResponse>(
                    stream);

        Assert.AreEqual(
            response,
            received);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(16385)]
    public async Task InvalidFrameLength_IsRejected(
        int length)
    {
        byte[] header = new byte[4];

        BinaryPrimitives.WriteInt32LittleEndian(
            header,
            length);

        using var stream =
            new MemoryStream(header);

        await Assert
            .ThrowsExactlyAsync<InvalidDataException>(
                async () =>
                {
                    await PipeProtocol
                        .ReadAsync<ServiceRequest>(
                            stream);
                });
    }

    [TestMethod]
    public async Task TruncatedMessage_IsRejected()
    {
        byte[] header = new byte[4];

        BinaryPrimitives.WriteInt32LittleEndian(
            header,
            100);

        using var stream =
            new MemoryStream(header);

        await Assert
            .ThrowsExactlyAsync<EndOfStreamException>(
                async () =>
                {
                    await PipeProtocol
                        .ReadAsync<ServiceRequest>(
                            stream);
                });
    }
}