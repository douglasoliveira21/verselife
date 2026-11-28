using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LifeVerse.Unity.World
{
    /// <summary>The bytes of a file as the body of a request, written in pieces so that what has left can be told as it leaves.</summary>
    public sealed class ProgressContent : HttpContent
    {
        public const int Piece = 64 * 1024;
        private readonly byte[] _bytes; private readonly Action<long> _sent; private readonly CancellationToken _ct;

        public ProgressContent(byte[] bytes, Action<long> sent, CancellationToken ct = default) { _bytes = bytes ?? Array.Empty<byte>(); _sent = sent; _ct = ct; }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context)
        {
            _sent?.Invoke(0);   // a second attempt (after the session is renewed) starts again from nothing
            for (var at = 0; at < _bytes.Length; at += Piece)
            {
                var count = Math.Min(Piece, _bytes.Length - at);
                await stream.WriteAsync(_bytes, at, count, _ct).ConfigureAwait(false);
                _sent?.Invoke(at + count);
            }
        }

        protected override bool TryComputeLength(out long length) { length = _bytes.Length; return true; }
    }
}
