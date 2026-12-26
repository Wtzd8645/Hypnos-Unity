using System;
using System.IO;
using System.IO.Compression;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class GameSaveRecord
    {
        internal static byte[] Encode(byte formatVersion, byte[] content, DateTime writtenAtUtc, byte[] summary)
        {
            using MemoryStream stream = new MemoryStream();
            using BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(writtenAtUtc.Ticks);
            writer.Write(content.Length);
            writer.Write(summary?.Length ?? -1);
            if (summary != null)
                writer.Write(summary);

            using (DeflateStream compressor = new DeflateStream(stream, CompressionMode.Compress, true))
                compressor.Write(content, 0, content.Length);
            return StorageRecord.Encode(formatVersion, StorageRecord.Deflate, stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }

        internal static bool TryRead(byte[] bytes, out GameSaveRecord record)
        {
            record = null;
            if (!StorageRecord.TryRead(bytes, StorageRecord.Deflate, out byte version, out ArraySegment<byte> payload) ||
                payload.Count < sizeof(long) + 2 * sizeof(int))
                return false;

            using MemoryStream stream = new MemoryStream(bytes, payload.Offset, payload.Count, false);
            using BinaryReader reader = new BinaryReader(stream);
            long ticks = reader.ReadInt64();
            int contentLength = reader.ReadInt32();
            int summaryLength = reader.ReadInt32();
            if (ticks < 0 || ticks > DateTime.MaxValue.Ticks || contentLength < 0 ||
                summaryLength < -1 || summaryLength > stream.Length - stream.Position)
                return false;

            byte[] summary = summaryLength < 0 ? null : reader.ReadBytes(summaryLength);
            record = new GameSaveRecord(version, new DateTime(ticks, DateTimeKind.Utc), summary,
                payload.Slice((int)stream.Position), contentLength);
            return true;
        }

        private readonly ArraySegment<byte> compressed;
        private readonly int contentLength;

        internal byte FormatVersion { get; }
        internal DateTime WrittenAtUtc { get; }
        internal byte[] Summary { get; }

        private GameSaveRecord(byte formatVersion, DateTime writtenAtUtc, byte[] summary, ArraySegment<byte> compressed, int contentLength)
        {
            FormatVersion = formatVersion;
            WrittenAtUtc = writtenAtUtc;
            Summary = summary;
            this.compressed = compressed;
            this.contentLength = contentLength;
        }

        internal bool TryDecompress(out byte[] content)
        {
            content = null;
            using MemoryStream input = new MemoryStream(compressed.Array, compressed.Offset, compressed.Count, false);
            using MemoryStream output = new MemoryStream();
            try
            {
                using DeflateStream decompressor = new DeflateStream(input, CompressionMode.Decompress);
                decompressor.CopyTo(output);
            }
            catch (InvalidDataException)
            {
                return false;
            }
            catch (IOException)
            {
                // Mono may report malformed Deflate bytes as an I/O error even on a memory stream.
                return false;
            }

            if (output.Length != contentLength)
                return false;

            content = output.ToArray();
            return true;
        }
    }
}