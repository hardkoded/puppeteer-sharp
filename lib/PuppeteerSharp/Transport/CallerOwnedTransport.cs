using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.Transport
{
    /// <summary>
    /// Wraps <see cref="ConnectOptions.Transport"/> while puppeteer connects. As upstream, a failed
    /// connect leaves the transport of the caller open, and a browser which connected closes it.
    /// </summary>
    internal sealed class CallerOwnedTransport : IConnectionTransport
    {
        private readonly IConnectionTransport _transport;
        private volatile bool _isAdopted;

        public CallerOwnedTransport(IConnectionTransport transport)
        {
            _transport = transport;
            _transport.MessageReceived += OnMessageReceived;
            _transport.Closed += OnClosed;
        }

        public event EventHandler<TransportClosedEventArgs> Closed;

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        public bool IsClosed => _transport.IsClosed;

        public void StopReading()
        {
            if (_isAdopted)
            {
                _transport.StopReading();
            }
        }

        public Task SendAsync(byte[] message) => _transport.SendAsync(message);

        public void Dispose()
        {
            // The caller can use the transport again, so this connection must not stay subscribed.
            _transport.MessageReceived -= OnMessageReceived;
            _transport.Closed -= OnClosed;

            if (_isAdopted)
            {
                _transport.Dispose();
            }
        }

        // The connect succeeded, so closing the connection closes the transport from now on.
        internal void Adopt() => _isAdopted = true;

        private void OnMessageReceived(object sender, MessageReceivedEventArgs e) =>
            MessageReceived?.Invoke(this, e);

        private void OnClosed(object sender, TransportClosedEventArgs e) => Closed?.Invoke(this, e);
    }
}
