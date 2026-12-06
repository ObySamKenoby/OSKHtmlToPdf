using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace OSKHtmlToPdf.Cli.Tests.TestSupport
{
    /// <summary>
    /// Standard input fed by the test one line at a time, as a pipe: a read waits until a line is written or the input is
    /// completed, so that the test can act between the lines of the batch mode
    /// </summary>
    internal sealed class LineFeedStream : Stream
    {
        #region Fields

        private readonly BlockingCollection<byte[]> _chunks;
        private          byte[]                     _current;
        private          int                        _position;

        #endregion

        #region Properties

        /// <inheritdoc/>
        public override bool CanRead  => true;
        /// <inheritdoc/>
        public override bool CanSeek  => false;
        /// <inheritdoc/>
        public override bool CanWrite => false;
        /// <inheritdoc/>
        public override long Length   => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an input without lines
        /// </summary>
        public LineFeedStream()
        {
            _chunks   = new BlockingCollection<byte[]>();
            _current  = Array.Empty<byte>();
            _position = 0;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Writes a line, in UTF-8 with its terminator
        /// </summary>
        /// <param name="line">Text of the line</param>
        public void WriteLine(string line)
            => _chunks.Add(Encoding.UTF8.GetBytes(line + "\n"));

        /// <summary>
        /// Ends the input: the reads after the last line return 0
        /// </summary>
        public void Complete()
            => _chunks.CompleteAdding();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            var result = 0;

            if (_position >= _current.Length && _chunks.TryTake(out var chunk, System.Threading.Timeout.Infinite))
            {
                _current  = chunk;
                _position = 0;
            }

            if (_position < _current.Length)
            {
                result = Math.Min(count, _current.Length - _position);
                Array.Copy(_current, _position, buffer, offset, result);
                _position += result;
            }

            return result;
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        /// <summary>
        /// Releases the lines not read
        /// </summary>
        /// <param name="disposing">True when called by Dispose</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _chunks.Dispose();
            }

            base.Dispose(disposing);
        }

        #endregion
    }
}
