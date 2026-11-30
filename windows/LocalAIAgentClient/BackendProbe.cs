using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LocalAIAgentClient
{
    internal sealed class BackendProbe : IDisposable
    {
        private readonly HttpClient http = new HttpClient(new HttpClientHandler {
            UseProxy = false, UseCookies = false, AllowAutoRedirect = false
        }) { Timeout = TimeSpan.FromSeconds(2) };

        internal async Task<bool> Running(Host host, CancellationToken cancel = default)
        {
            if (host == null) return false;
            try {
                using (var response = await http.GetAsync(host.Origin, HttpCompletionOption.ResponseHeadersRead, cancel))
                    return response.StatusCode == HttpStatusCode.Unauthorized;
            } catch (HttpRequestException) { return false; }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return false; }
        }

        internal async Task WaitForStart(Func<Host> read, TimeSpan timeout, CancellationToken lifetime)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime)) {
                deadline.CancelAfter(timeout);
                try {
                    while (!await Running(read(), deadline.Token))
                        await Task.Delay(TimeSpan.FromSeconds(1), deadline.Token);
                } catch (OperationCanceledException) when (!lifetime.IsCancellationRequested && deadline.IsCancellationRequested) {
                    throw new TimeoutException($"等待 {timeout.TotalSeconds:0} 秒后仍未能连接本机后台。");
                }
            }
        }

        public void Dispose() => http.Dispose();
    }
}
