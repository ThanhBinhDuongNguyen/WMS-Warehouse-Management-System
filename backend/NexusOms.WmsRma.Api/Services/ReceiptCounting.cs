using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Contracts;
namespace NexusOms.WmsRma.Api.Services;
public sealed record ReceiptCountInput(int Round,int Counted,bool SealIntact,string Reason,Guid? EvidenceId,Guid RequestId,int ExpectedVersion);
public partial class WmsService
{
    public async Task<ReceiptInspection> RecordReceiptCountAsync(Guid id,ReceiptCountInput input)
    {
        if(input.Round is not (1 or 2)||input.Counted<0||input.RequestId==Guid.Empty||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>1000) throw new InvalidOperationException("Cần lượt đếm, số lượng không âm, request ID và lý do/chứng từ nguồn.");
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        await using var tx=await db.Database.BeginTransactionAsync();
        var work=await db.WorkOrders.Include(x=>x.Inspection).SingleOrDefaultAsync(x=>x.Id==id&&x.Kind==WorkKind.Receipt)??throw new InvalidOperationException("Không tìm thấy phiếu nhập.");
        var existing=work.Inspection;
        if(existing is not null && (input.Round==1?existing.FirstRequestId:existing.SecondRequestId)==input.RequestId)
        {
            if((input.Round==1?existing.FirstHash:existing.SecondHash)!=hash||(input.Round==1?existing.FirstBy:existing.SecondBy)!=Actor) throw new InvalidOperationException("Request ID đã có payload hoặc người đếm khác.");
            return existing;
        }
        if(work.Status is not (WorkStatus.Scheduled or WorkStatus.QcPending)) throw new InvalidOperationException("Lượt đếm đã khóa theo workflow; không sửa kết quả sau QC.");
        await EnsureReceiptPlanNotHeldAsync(work);
        if((existing?.Version??0)!=input.ExpectedVersion) throw new InvalidOperationException("Hồ sơ đếm đã thay đổi; tải lại trước khi ghi nhận.");
        if(input.EvidenceId is Guid proof && !await db.WorkOrderEvidence.AnyAsync(x=>x.Id==proof&&x.WorkOrderId==id)) throw new InvalidOperationException("Chứng từ phải thuộc phiếu nhập hiện tại.");
        if(!input.SealIntact && input.EvidenceId is null) throw new InvalidOperationException("Seal/kiện hỏng cần ảnh hoặc chứng từ đã tải lên phiếu.");
        var previousCount=existing is {PhysicalReceived:true} ? existing.SecondCount??existing.FirstCount : 0;
        ReceiptInspection item;
        if(input.Round==1)
        {
            if(existing is not null) throw new InvalidOperationException("Lượt đầu đã khóa, không ghi đè. Người khác có thể đếm lại.");
            item=new ReceiptInspection{WorkOrderId=id,ExpectedQuantity=work.ProcurementExpectedQuantity??work.Quantity,Tolerance=await ReceiptToleranceAsync(),FirstCount=input.Counted,FirstBy=Actor,FirstRequestId=input.RequestId,FirstHash=hash,FirstSealIntact=input.SealIntact,FirstReason=input.Reason.Trim(),FirstEvidenceId=input.EvidenceId};
            db.ReceiptInspections.Add(item);work.Inspection=item;
        }
        else
        {
            item=existing??throw new InvalidOperationException("Cần khóa lượt đầu trước khi đếm lại.");
            if(item.FirstBy==Actor||item.SecondCount is not null) throw new InvalidOperationException("Lượt hai phải do người khác thực hiện và không được ghi đè.");
            if(item.HoldResolvedBy is not null)
            {
                Audit("Receipt hold resolution superseded",JsonSerializer.Serialize(new{item.HoldResolvedBy,item.HoldResolution,item.HoldEvidenceId,previousVersion=item.Version,reason="Independent recount requires a new hold decision"}),work.Id);
                item.HoldResolvedBy=null;item.HoldResolution=null;item.HoldEvidenceId=null;
            }
            item.SecondCount=input.Counted;item.SecondBy=Actor;item.SecondRequestId=input.RequestId;item.SecondHash=hash;item.SecondSealIntact=input.SealIntact;item.SecondReason=input.Reason.Trim();item.SecondEvidenceId=input.EvidenceId;item.SecondAt=DateTimeOffset.UtcNow;item.Version++;
        }
        var balance=await BalanceAsync(work.Sku,work.Location,allowNewLocation:true);
        var delta=checked(input.Counted-previousCount);
        var physical=(long)balance.OnHand+delta;var quarantine=(long)balance.Quarantine+delta;
        if(physical>int.MaxValue||quarantine is <0 or >int.MaxValue||physical<quarantine+balance.Reserved)throw new InvalidOperationException("Tồn cách ly không khớp hồ sơ đếm hoặc vượt giới hạn; cần đối chiếu trước khi tiếp tục.");
        balance.OnHand=(int)physical;balance.Quarantine=(int)quarantine;
        item.PhysicalReceived=true;work.StockHold=WorkStockHold.Quarantined;
        if(delta!=0)Move(balance,delta,StockMovementType.Receipt,work.Code,$"Nhận cách ly theo lượt đếm {input.Round}; hồ sơ {work.Id}");
        work.Status=WorkStatus.QcPending;work.UpdatedAt=DateTimeOffset.UtcNow;
        Audit("Receipt count locked",JsonSerializer.Serialize(new{work.Code,input.Round,input.Counted,input.SealIntact,input.Reason,input.EvidenceId,actor=Actor,item.Version}),work.Id);
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
    public async Task<ReceiptInspection> ResolveReceiptHoldAsync(Guid id,int version,Guid evidenceId,string reason)
    {
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>1000) throw new InvalidOperationException("Cần kết luận kiểm tra và chứng từ.");
        await using var tx=await db.Database.BeginTransactionAsync();
        var item=await db.ReceiptInspections.Include(x=>x.WorkOrder).SingleOrDefaultAsync(x=>x.WorkOrderId==id)??throw new InvalidOperationException("Không tìm thấy hồ sơ đếm.");
        if(item.HoldResolvedBy==Actor&&item.Version==version+1&&item.HoldEvidenceId==evidenceId&&item.HoldResolution==reason.Trim())return item;
        if(item.Version!=version||item.WorkOrder.Status!=WorkStatus.QcPending||item.HoldResolvedBy is not null||item.FirstSealIntact&&item.SecondSealIntact is not false)throw new InvalidOperationException("Hồ sơ không cần giải quyết hoặc đã đổi phiên bản.");
        if(item.FirstBy==Actor||item.SecondBy==Actor||item.WorkOrder.CreatedBy==Actor)throw new InvalidOperationException("Người kết luận phải độc lập với người lập và người đếm.");
        if(!await db.WorkOrderEvidence.AnyAsync(x=>x.Id==evidenceId&&x.WorkOrderId==id))throw new InvalidOperationException("Cần ảnh/biên bản thuộc phiếu nhập.");
        item.HoldResolvedBy=Actor;item.HoldResolution=reason.Trim();item.HoldEvidenceId=evidenceId;item.Version++;
        Audit("Receipt hold resolved",JsonSerializer.Serialize(new{item.WorkOrder.Code,reason,evidenceId,actor=Actor,item.Version}),id);
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
    public async Task<ReceiptInspection> DisposeReceiptRejectedAsync(Guid id,int version,string disposition,Guid evidenceId,string reason)
    {
        if(disposition is not ("Rtv" or "Repair" or "Dispose")||string.IsNullOrWhiteSpace(reason)||reason.Length>1000)throw new InvalidOperationException("Cần định đoạt hợp lệ, lý do và chứng từ bàn giao vật lý.");
        await using var tx=await db.Database.BeginTransactionAsync();
        var item=await db.ReceiptInspections.Include(x=>x.WorkOrder).SingleOrDefaultAsync(x=>x.WorkOrderId==id)??throw new InvalidOperationException("Không tìm thấy hồ sơ nhận.");
        if(item.RejectedDisposedBy==Actor&&item.Version==version+1&&item.RejectedDisposition==disposition&&item.RejectedReason==reason.Trim()&&item.RejectedEvidenceId==evidenceId)return item;
        if(item.Version!=version||!item.PhysicalReceived||item.RejectedQuantity is not >0||item.RejectedDisposition is not null||item.WorkOrder.Status is not (WorkStatus.PutAway or WorkStatus.QcHold))throw new InvalidOperationException("Cần QC đã chốt và phần đạt đã cất; lượng loại còn cách ly, đúng phiên bản và chưa xử lý.");
        if(item.WorkOrder.CreatedBy==Actor||item.WorkOrder.QcBy==Actor)throw new InvalidOperationException("Người chốt hàng loại phải độc lập với người lập phiếu và người QC.");
        if(!await db.WorkOrderEvidence.AnyAsync(x=>x.Id==evidenceId&&x.WorkOrderId==id))throw new InvalidOperationException("Chứng từ phải được tải lên đúng phiếu nhận.");
        var row=await BalanceAsync(item.WorkOrder.Sku,item.WorkOrder.Location);var quantity=item.RejectedQuantity.Value;
        if(row.Quarantine<quantity||row.OnHand<quantity)throw new InvalidOperationException("Không đủ tồn nhận bị loại trong cách ly; cần đối chiếu trước khi chốt.");
        row.Quarantine-=quantity;row.OnHand-=quantity;
        Move(row,-quantity,StockMovementType.Receipt,item.WorkOrder.Code+":REJECTED",$"Xuất hàng loại {disposition}; chứng từ {evidenceId}; {reason.Trim()}");
        if(item.WorkOrder.Status==WorkStatus.QcHold){item.WorkOrder.StockHold=WorkStockHold.None;item.WorkOrder.StockPosted=true;}
        item.WorkOrder.UpdatedAt=DateTimeOffset.UtcNow;
        item.RejectedDisposition=disposition;item.RejectedDisposedBy=Actor;item.RejectedReason=reason.Trim();item.RejectedEvidenceId=evidenceId;item.RejectedDisposedAt=DateTimeOffset.UtcNow;item.Version++;
        Audit("Rejected receipt physically disposed",JsonSerializer.Serialize(new{item.WorkOrder.Code,quantity,disposition,evidenceId,reason,actor=Actor,item.Version,financialEffect="NONE"}),id);
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
    public async Task<int> ReceiptToleranceAsync()=>await db.WarehousePolicies.Where(x=>x.Id==1).Select(x=>(int?)x.ReceiptCountTolerance).SingleOrDefaultAsync()??0;
    private async Task<ReceiptInspection> CheckReceiptCountForQcAsync(WorkOrder work,TransitionRequest input)
    {
        var count=await db.ReceiptInspections.SingleOrDefaultAsync(x=>x.WorkOrderId==work.Id)??throw new InvalidOperationException("Cần khóa lượt đếm mù đầu trước khi chốt QC.");
        if(Math.Abs((long)count.FirstCount-count.ExpectedQuantity)>count.Tolerance&&count.SecondCount is null)throw new InvalidOperationException("Lệch vượt dung sai; cần lượt đếm lại độc lập và lý do.");
        if((!count.FirstSealIntact||count.SecondSealIntact is false)&&count.HoldResolvedBy is null)throw new InvalidOperationException("Seal/kiện hỏng đang chờ giám sát độc lập kết luận bằng chứng từ; chưa được mở bán.");
        if(context?.HttpContext?.User.Identity?.IsAuthenticated==true&&(count.FirstBy==Actor||count.SecondBy==Actor))throw new InvalidOperationException("Người đếm và người QC phải khác nhau.");
        var actual=count.SecondCount??count.FirstCount;
        if(input.CountedQuantity!=actual||input.RejectedQuantity is null or <0||input.RejectedQuantity>actual)throw new InvalidOperationException("Kết quả QC phải dùng số đếm đã khóa và số loại hợp lệ.");
        return count;
    }
}
