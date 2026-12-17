using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace Valuzy.Sage.Connector
{
    internal sealed class QueueClient : IDisposable
    {
        private readonly HttpClient http;

        public QueueClient(Uri endpoint, string key)
        {
            if (endpoint == null || !endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps ||
                endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
                !endpoint.AbsolutePath.EndsWith("/", StringComparison.Ordinal))
                throw new ArgumentException("URL base HTTPS inválido; deve terminar em /.");
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Chave da fila em falta.");
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            http.BaseAddress = endpoint;
            http.Timeout = TimeSpan.FromSeconds(20);
            http.MaxResponseContentBufferSize = 64 * 1024;
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        public QueueJob Claim(CancellationToken token)
        {
            using (var input = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"))
            using (var response = http.PostAsync("jobs/claim", input, token).GetAwaiter().GetResult())
            {
                if (response.StatusCode == HttpStatusCode.NoContent) return null;
                if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("Resposta inesperada da fila.");
                if (response.Content.Headers.ContentType?.MediaType != "application/json")
                    throw new InvalidDataException("A fila não devolveu JSON.");
                using (var data = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    return (QueueJob)new DataContractJsonSerializer(typeof(QueueJob)).ReadObject(data);
            }
        }

        public void Complete(QueueResult result, CancellationToken token)
        {
            using (var data = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(QueueResult)).WriteObject(data, result);
                data.Position = 0;
                using (var input = new StreamContent(data))
                {
                    input.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using (var response = http.PostAsync("jobs/complete", input, token).GetAwaiter().GetResult())
                        if (response.StatusCode != HttpStatusCode.NoContent)
                            throw new HttpRequestException("Conclusão não confirmada pela fila.");
                }
            }
        }

        public void Dispose() => http.Dispose();
    }
}
