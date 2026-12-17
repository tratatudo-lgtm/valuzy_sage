using System;

namespace Valuzy.Sage.Connector
{
    internal interface ISageAdapter : IDisposable
    {
        string ReadCustomer(string code);
        string ReadItem(string code);
        string ReadInvoice(string type, string series, int number);
        string CreateInPreparationFromApprovedWorkOrder(string workOrderRef, string approvalRef);
    }

    internal sealed class DemoSageAdapter : ISageAdapter
    {
        public string ReadCustomer(string code) => code == "CLIENTE-TESTE" ? code : null;
        public string ReadItem(string code) => code == "ARTIGO-TESTE" ? code : null;
        public string ReadInvoice(string type, string series, int number) =>
            type == "FT" && series == "TESTE" && number == 1 ? "FT/TESTE/1" : null;
        public string CreateInPreparationFromApprovedWorkOrder(string workOrderRef, string approvalRef) =>
            throw new NotSupportedException("A preparação real está desativada.");
        public void Dispose() { }
    }

    internal sealed class CustomerController
    {
        private readonly ISageAdapter sage;
        public CustomerController(ISageAdapter sage) { this.sage = sage; }
        public string Read(string code) => sage.ReadCustomer(code);
    }

    internal sealed class ItemController
    {
        private readonly ISageAdapter sage;
        public ItemController(ISageAdapter sage) { this.sage = sage; }
        public string Read(string code) => sage.ReadItem(code);
    }

    internal sealed class SalesDocumentController
    {
        private readonly ISageAdapter sage;
        public SalesDocumentController(ISageAdapter sage) { this.sage = sage; }
        public string Read(string type, string series, int number) => sage.ReadInvoice(type, series, number);
        // Não chamar até haver aprovação validada no servidor, referência única e reconciliação durável.
        public string CreateInPreparation(string workOrderRef, string approvalRef) =>
            sage.CreateInPreparationFromApprovedWorkOrder(workOrderRef, approvalRef);
    }

    internal sealed class JobDispatcher
    {
        private readonly string companyId;
        private readonly CustomerController customers;
        private readonly ItemController items;
        private readonly SalesDocumentController sales;

        public JobDispatcher(string companyId, ISageAdapter sage)
        {
            this.companyId = companyId;
            customers = new CustomerController(sage);
            items = new ItemController(sage);
            sales = new SalesDocumentController(sage);
        }

        private static bool Valid(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128;

        public QueueResult Dispatch(QueueJob job)
        {
            if (job == null || !Valid(job.JobId) || !Valid(job.LeaseToken))
                throw new InvalidOperationException("Pedido sem identificador ou concessão válidos.");

            var result = new QueueResult { JobId = job.JobId, LeaseToken = job.LeaseToken, Status = "rejected" };
            if (!string.Equals(job.CompanyId, companyId, StringComparison.Ordinal))
            {
                result.Code = "company_mismatch";
                return result;
            }

            switch (job.Operation)
            {
                case "customer.read" when Valid(job.Code): result.RecordRef = customers.Read(job.Code); break;
                case "item.read" when Valid(job.Code): result.RecordRef = items.Read(job.Code); break;
                case "invoice.read" when Valid(job.DocumentType) && Valid(job.DocumentSeries) && job.DocumentNumber > 0:
                    result.RecordRef = sales.Read(job.DocumentType, job.DocumentSeries, job.DocumentNumber); break;
                case "sales_document.prepare": result.Code = "write_disabled"; return result;
                default: result.Code = "invalid_or_unsupported_operation"; return result;
            }

            result.Status = result.RecordRef == null ? "not_found" : "ok";
            return result;
        }
    }
}
