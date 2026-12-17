using System;
using System.Configuration;
using System.Threading;

namespace Valuzy.Sage.Connector
{
    internal static class Program
    {
        private static QueueJob DemoJob(string operation) => new QueueJob
        {
            JobId = "job-teste", LeaseToken = "lease-teste", CompanyId = "TESTE", Operation = operation,
            DocumentType = "FT", DocumentSeries = "TESTE", DocumentNumber = 1
        };

        private static bool Smoke()
        {
            using (var demo = new DemoSageAdapter())
            {
                var dispatch = new JobDispatcher("TESTE", demo);
                var customer = DemoJob("customer.read"); customer.Code = "CLIENTE-TESTE";
                var item = DemoJob("item.read"); item.Code = "ARTIGO-TESTE";
                var wrongCompany = DemoJob("invoice.read"); wrongCompany.CompanyId = "OUTRA";
                return dispatch.Dispatch(customer).RecordRef == customer.Code &&
                    dispatch.Dispatch(item).RecordRef == item.Code &&
                    dispatch.Dispatch(DemoJob("invoice.read")).RecordRef == "FT/TESTE/1" &&
                    dispatch.Dispatch(DemoJob("sales_document.prepare")).Code == "write_disabled" &&
                    dispatch.Dispatch(wrongCompany).Code == "company_mismatch";
            }
        }

        // Chamadas de negócio síncronas: não mudar de thread durante uma chamada COM futura.
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test")
            {
                bool ok = Smoke();
                Console.WriteLine(ok ? "Teste local de dados fictícios OK." : "O teste local falhou.");
                return ok ? 0 : 1;
            }
            if (args.Length != 1 || args[0] != "--demo")
            {
                Console.WriteLine("Esqueleto sem acesso ao Sage. Usar --self-test ou --demo com uma fila de testes.");
                return 2;
            }

            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler stop = (sender, evt) => { evt.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += stop;
                try
                {
                    var settings = ConfigurationManager.AppSettings;
                    if (!Uri.TryCreate(settings["QueueBaseUrl"], UriKind.Absolute, out Uri endpoint) ||
                        endpoint.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) ||
                        !int.TryParse(settings["PollSeconds"], out int seconds) || seconds < 5 || seconds > 300 ||
                        string.IsNullOrWhiteSpace(settings["QueueApiKeyEnv"]) ||
                        string.IsNullOrWhiteSpace(settings["SageCompanyId"]) ||
                        settings["SageCompanyId"] == "EMPRESA_TESTE_A_CONFIRMAR")
                    {
                        Console.Error.WriteLine("Configurar o URL e a empresa da fila de testes.");
                        return 2;
                    }
                    string key = Environment.GetEnvironmentVariable(settings["QueueApiKeyEnv"]);
                    using (var queue = new QueueClient(endpoint, key))
                    using (var sage = new DemoSageAdapter())
                    {
                        var dispatch = new JobDispatcher(settings["SageCompanyId"], sage);
                        while (!cancellation.IsCancellationRequested)
                        {
                            var job = queue.Claim(cancellation.Token);
                            if (job != null) queue.Complete(dispatch.Dispatch(job), cancellation.Token);
                            cancellation.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(seconds));
                        }
                    }
                    return 0;
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 0; }
                catch (Exception)
                {
                    // Não imprimir URLs, pedidos, respostas, chaves, ou dados Sage.
                    Console.Error.WriteLine("Conector interrompido. Verificar a configuração e o estado da fila antes de reiniciar.");
                    return 1;
                }
                finally { Console.CancelKeyPress -= stop; }
            }
        }
    }
}
