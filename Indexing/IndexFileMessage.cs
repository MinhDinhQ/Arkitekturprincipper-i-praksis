using System.Text;
using System.Text.Json;

namespace Indexing;

/// <summary>
/// Beskeden i køen: "indeksér denne fil". Én besked pr. mail, så arbejdet kan
/// fordeles mail for mail mellem de workers, der lytter på køen.
/// </summary>
public record IndexFileMessage(string Path)
{
    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static IndexFileMessage FromBytes(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<IndexFileMessage>(body.Span)
        ?? throw new InvalidDataException("Tom besked: " + Encoding.UTF8.GetString(body.Span));
}
