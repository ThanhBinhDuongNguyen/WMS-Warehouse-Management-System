using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Api.Services;
public sealed record QcCorrectionInput(DateTimeOffset ExpectedUpdatedAt,WorkStatus NewStatus,Guid EvidenceId,string Reason,Guid RequestId);
public partial class WmsService
{
    public async Task<QcCorrection> ProposeQcCorrectionAsync(Guid workId,QcCorrectionInput input)
    {
        if(input.NewStatus is not (WorkStatus.QcAccepted or WorkStatus.QcHold)||input.RequestId==Guid.Empty||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>1000)throw new InvalidOperationException("Cần kết luận mới, lý do, chứng từ và request ID hợp lệ.");
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{workId,input})));
        await using var tx=await db.Database.BeginTransactionAsync();
        var replay=await db.QcCorrections.SingleOrDefaultAsync(x=>x.RequestId==input.RequestId);
        if(replay is not null){if(replay.PayloadHash!=hash||replay.ProposedBy!=Actor)throw new InvalidOperationException("Request ID đã có nội dung hoặc người lập khác.");return replay;}
        var work=await db.WorkOrders.SingleOrDefaultAsync(x=>x.Id==workId&&x.Kind==WorkKind.Rma)??throw new InvalidOperationException("Không tìm thấy hồ sơ hoàn.");
        if(work.UpdatedAt!=input.ExpectedUpdatedAt||work.Status is not (WorkStatus.QcAccepted or WorkStatus.QcHold or WorkStatus.Restocked))throw new InvalidOperationException("Chỉ sửa QC đã chốt; hồ sơ đã đổi hoặc đã xuất vật lý. Hàng đã xuất cần chứng từ nhận lại, không đảo tồn bằng sửa QC.");
        var old=work.Status==WorkStatus.Restocked?WorkStatus.QcAccepted:work.Status;
        if(input.NewStatus==old)throw new InvalidOperationException("Kết luận mới phải khác kết luận QC hiện hành.");
        if(!await db.WorkOrderEvidence.AnyAsync(x=>x.Id==input.EvidenceId&&x.WorkOrderId==workId))throw new InvalidOperationException("Cần chứng từ đã tải lên đúng hồ sơ hoàn.");
        if(await db.QcCorrections.AnyAsync(x=>x.WorkOrderId==workId&&x.Status=="PendingApproval"))throw new InvalidOperationException("Hồ sơ đang có đề nghị sửa QC chờ duyệt.");
        var item=new QcCorrection{WorkOrderId=workId,RequestId=input.RequestId,PayloadHash=hash,ExpectedUpdatedAt=work.UpdatedAt,PreviousStatus=work.Status,PreviousQcBy=work.QcBy,NewStatus=input.NewStatus,EvidenceId=input.EvidenceId,Reason=input.Reason.Trim(),ProposedBy=Actor};db.QcCorrections.Add(item);
        Audit("QC correction proposed",JsonSerializer.Serialize(new{item.Id,work.Code,item.PreviousStatus,item.NewStatus,item.EvidenceId,item.Reason,actor=Actor}),workId);
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
    public async Task<QcCorrection?> ReviewQcCorrectionAsync(Guid workId,Guid id,int version,bool approve,string reason)
    {
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>1000)throw new InvalidOperationException("Cần lý do quyết định tối đa 1000 ký tự.");
        await using var tx=await db.Database.BeginTransactionAsync();
        var item=await db.QcCorrections.SingleOrDefaultAsync(x=>x.Id==id&&x.WorkOrderId==workId);if(item is null)return null;
        var work=await db.WorkOrders.SingleAsync(x=>x.Id==workId);
        if(Actor==item.ProposedBy||Actor==work.CreatedBy||Actor==item.PreviousQcBy||Actor==work.ReceivedBy)throw new InvalidOperationException("Người duyệt sửa QC phải khác người lập phiếu, người QC cũ và người đề nghị.");
        var status=approve?"Approved":"Rejected";
        if(item.Status==status&&item.Version==version+1&&item.ReviewedBy==Actor&&item.ReviewReason==reason.Trim())return item;
        if(item.Status!="PendingApproval"||item.Version!=version)throw new InvalidOperationException("Đề nghị đã được quyết định hoặc sai phiên bản.");
        if(approve)
        {
            if(work.UpdatedAt!=item.ExpectedUpdatedAt||work.Status!=item.PreviousStatus)throw new InvalidOperationException("Hồ sơ vật lý đã thay đổi; từ chối và lập lại đề nghị trên dữ liệu mới.");
            if(item.NewStatus==WorkStatus.QcAccepted&&work.SerialIssue is not null)throw new InvalidOperationException("Sửa QC không được bỏ qua sai serial/đơn gốc; cần đối chiếu nguồn trước.");
            if(work.Status==WorkStatus.Restocked)
            {
                var row=await BalanceAsync(work.Sku,work.Location);
                if((long)row.OnHand-row.Quarantine-row.Reserved<work.Quantity)throw new InvalidOperationException("Hàng đã giữ cho đơn khác hoặc không còn tại vị trí; không được kéo về cách ly bằng sửa QC.");
                if(work.SerialRequired)
                {
                    var keys=SerialKeys(work.Serial);var units=await db.SerialStocks.Where(x=>keys.Contains(x.SerialKey)).ToListAsync();
                    if(keys.Length!=work.Quantity||units.Count!=keys.Length||units.Any(x=>x.State!="InStock"||x.Sku!=work.Sku||x.Location!=work.Location||x.ActiveWorkOrderId is not null))throw new InvalidOperationException("Serial không còn sẵn tại vị trí để đưa lại cách ly.");
                    foreach(var unit in units){unit.State="Quarantined";unit.ActiveWorkOrderId=work.Id;unit.Version++;TraceSerial(unit.SerialKey,work,"QcCorrectionRequarantine","Sửa QC đã duyệt: "+item.Id);}
                }
                row.Quarantine=checked(row.Quarantine+work.Quantity);work.StockHold=WorkStockHold.Quarantined;work.StockPosted=false;
                Move(row,0,StockMovementType.Rma,"QC-CORRECTION:"+item.Id,"Bù phân loại: đưa lại cách ly sau sửa QC; không tăng physical");
            }
            ReopenRma(work,"QC đã được sửa có phê duyệt; cần đối chiếu lại kết quả tài chính.");
            work.LastQcStatus=item.NewStatus;work.LastQcAt=DateTimeOffset.UtcNow;work.Status=item.NewStatus;work.Disposition=null;work.QcBy=Actor;work.UpdatedAt=DateTimeOffset.UtcNow;
        }
        item.Status=status;item.Version++;item.ReviewedBy=Actor;item.ReviewReason=reason.Trim();item.ReviewedAt=DateTimeOffset.UtcNow;
        Audit("QC correction reviewed",JsonSerializer.Serialize(new{item.Id,item.Status,item.PreviousStatus,item.NewStatus,item.PreviousQcBy,item.ProposedBy,item.ReviewedBy,item.EvidenceId,item.Reason,item.ReviewReason}),workId);
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
}
