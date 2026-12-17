using System.Runtime.Serialization;

namespace Valuzy.Sage.Connector
{
    [DataContract]
    internal sealed class QueueJob
    {
        [DataMember(Name = "jobId")] public string JobId { get; set; }
        [DataMember(Name = "leaseToken")] public string LeaseToken { get; set; }
        [DataMember(Name = "operation")] public string Operation { get; set; }
        [DataMember(Name = "companyId")] public string CompanyId { get; set; }
        [DataMember(Name = "code")] public string Code { get; set; }
        [DataMember(Name = "documentType")] public string DocumentType { get; set; }
        [DataMember(Name = "documentSeries")] public string DocumentSeries { get; set; }
        [DataMember(Name = "documentNumber")] public int DocumentNumber { get; set; }
        [DataMember(Name = "workOrderRef")] public string WorkOrderRef { get; set; }
        [DataMember(Name = "approvalRef")] public string ApprovalRef { get; set; }
    }

    [DataContract]
    internal sealed class QueueResult
    {
        [DataMember(Name = "jobId")] public string JobId { get; set; }
        [DataMember(Name = "leaseToken")] public string LeaseToken { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "code", EmitDefaultValue = false)] public string Code { get; set; }
        [DataMember(Name = "recordRef", EmitDefaultValue = false)] public string RecordRef { get; set; }
    }
}
