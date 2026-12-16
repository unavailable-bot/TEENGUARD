using System.Buffers.Binary;
using System.Text.Json;

namespace TeenGuard.Core.Contracts;

public static class PipeProtocol
{
    public const int Version = 1;

    public const string PipeName =
        "TeenGuard.Development.v1";

    public const string InstalledAdminPipeName =
        "TeenGuard.AdminLab.v1";

    public const string InstalledChildPipeName =
    "TeenGuard.Child.v1";

    public const int MaxPayloadBytes =
        16 * 1024;

    private static readonly JsonSerializerOptions
        JsonOptions = new()
        {
            MaxDepth = 16
        };

    public static async Task WriteAsync<T>(
        Stream stream,
        T message,
        CancellationToken cancellationToken = default)
    {
        byte[] payload =
            JsonSerializer.SerializeToUtf8Bytes(
                message,
                JsonOptions);

        ValidateLength(payload.Length);

        byte[] header = new byte[4];

        BinaryPrimitives.WriteInt32LittleEndian(
            header,
            payload.Length);

        await stream.WriteAsync(
            header.AsMemory(),
            cancellationToken);

        await stream.WriteAsync(
            payload.AsMemory(),
            cancellationToken);

        await stream.FlushAsync(
            cancellationToken);
    }

    public static async Task<T> ReadAsync<T>(
        Stream stream,
        CancellationToken cancellationToken = default)
        where T : class
    {
        byte[] header = new byte[4];

        await stream.ReadExactlyAsync(
            header.AsMemory(),
            cancellationToken);

        int length =
            BinaryPrimitives.ReadInt32LittleEndian(
                header);

        ValidateLength(length);

        byte[] payload = new byte[length];

        await stream.ReadExactlyAsync(
            payload.AsMemory(),
            cancellationToken);

        T? message =
            JsonSerializer.Deserialize<T>(
                payload,
                JsonOptions);

        return message
            ?? throw new InvalidDataException(
                "Получено пустое сообщение.");
    }

    private static void ValidateLength(int length)
    {
        if (length <= 0 ||
            length > MaxPayloadBytes)
        {
            throw new InvalidDataException(
                "Недопустимый размер сообщения.");
        }
    }
}