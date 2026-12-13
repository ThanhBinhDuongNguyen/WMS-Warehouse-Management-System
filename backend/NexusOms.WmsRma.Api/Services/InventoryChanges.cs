using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;

namespace NexusOms.WmsRma.Api.Services;

public partial class WmsService
{
    public async Task<InventoryChange> ProposeInventoryChangeAsync(string kind,string sku,string? location,int amount,string reason,Guid requestId,Guid? correctionOfMovementId=null,string? evidenceFileName=null,string? evidenceBase64=null)
    {
        if(requestId==Guid.Empty || kind is not ("Adjustment" or "Count" or "Correction") || string.IsNullOrWhiteSpace(reason) || reason.Length>1000 || kind=="Count" && amount<0 || kind=="Adjustment" && amount==0)
            throw new InvalidOperationException("Cần request ID, số lượng hợp lệ và lý do tối đa 1000 ký tự.");
        var proofHash=evidenceFileName is null&&evidenceBase64 is null?null:JsonSerializer.Serialize(new{evidenceFileName,evidenceBase64});
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(proofHash is not null?JsonSerializer.Serialize(new{kind,sku,location,amount,reason,correctionOfMovementId,proofHash}):(correctionOfMovementId is null?JsonSerializer.Serialize(new {kind,sku,location,amount,reason}):JsonSerializer.Serialize(new {kind,sku,location,amount,reason,correctionOfMovementId})))));
        await using var tx=await db.Database.BeginTransactionAsync();
        var replay=await db.InventoryChanges.SingleOrDefaultAsync(x=>x.RequestId==requestId);
        if(replay is not null) { if(replay.PayloadHash!=hash || replay.ProposedBy!=Actor) throw new InvalidOperationException("Request ID đã dùng cho đề nghị khác.");return replay; }
        var proof=EvidenceFiles.Decode(evidenceFileName,evidenceBase64);
        if(kind=="Correction")
        {
            var original=await db.StockMovements.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==correctionOfMovementId);
            if(original is null||original.Quantity==0||original.Quantity==int.MinValue||original.Type is not (StockMovementType.Adjustment or StockMovementType.Count))
                throw new InvalidOperationException("Chỉ điều chỉnh bù bút toán điều chỉnh/kiểm kê có lượng khác 0; chứng từ nhập/xuất/hoàn phải theo workflow gốc.");
            if(await db.InventoryChanges.AnyAsync(x=>x.CorrectionOfMovementId==original.Id&&x.Status!="Rejected"))throw new InvalidOperationException("Bút toán đã có đề nghị bù đang chờ hoặc đã duyệt.");
            sku=original.Sku;location=original.Location;amount=-original.Quantity;
        }
        else if(correctionOfMovementId is not null)throw new InvalidOperationException("Liên kết gốc chỉ áp dụng cho điều chỉnh bù.");
        var row=await BalanceAsync(sku,location);
        var target=kind=="Count"?(long)amount:(long)row.OnHand+amount;
        if(target!=row.OnHand&&await SerialSkuAsync(row.Sku))throw new InvalidOperationException("SKU quản lý serial cần chứng từ nhận/xuất/hoàn có serial; không thay lượng rời khỏi chuỗi serial.");
        if(target<row.Reserved+(long)row.Quarantine || target>int.MaxValue) throw new InvalidOperationException("Tồn đề nghị phải đủ cho giữ chỗ và cách ly.");
        var item=new InventoryChange { RequestId=requestId,PayloadHash=hash,Sku=row.Sku,Location=row.Location,Kind=kind,Amount=amount,ExpectedOnHand=row.OnHand,CorrectionOfMovementId=correctionOfMovementId,Reason=reason.Trim(),EvidenceFileName=proof.Name,EvidenceContentType=proof.Type,EvidenceContent=proof.Content,EvidenceSha256=proof.Hash,ProposedBy=Actor };
        db.InventoryChanges.Add(item);Audit("Inventory change proposed",JsonSerializer.Serialize(new {item.Id,kind,sku,location,amount,item.ExpectedOnHand,item.Reason,item.CorrectionOfMovementId,item.EvidenceSha256}));
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
    public async Task<InventoryChange?> ReviewInventoryChangeAsync(Guid id,int expectedVersion,bool approve,string reason)
    {
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>1000) throw new InvalidOperationException("Cần lý do quyết định tối đa 1000 ký tự.");
        await using var tx=await db.Database.BeginTransactionAsync();
        var item=await db.InventoryChanges.SingleOrDefaultAsync(x=>x.Id==id);if(item is null)return null;
        if(item.ProposedBy==Actor) throw new InvalidOperationException("Người đề nghị không được tự duyệt hoặc từ chối.");
        var decision=approve?"Approved":"Rejected";
        if(item.Status==decision && item.ReviewedBy==Actor && item.ReviewReason==reason.Trim() && item.Version==expectedVersion+1) return item;
        if(item.Version!=expectedVersion||item.Status!="PendingApproval") throw new InvalidOperationException("Đề nghị đã thay đổi hoặc đã được quyết định. Tải lại dữ liệu.");
        if(approve)
        {
            if(item.EvidenceContent is not {Length:>0})throw new InvalidOperationException("Đề nghị cũ chưa có chứng từ: từ chối và lập lại kèm tệp bằng chứng, không được duyệt thiếu hồ sơ.");
            var row=await BalanceAsync(item.Sku,item.Location);
            if(row.OnHand!=item.ExpectedOnHand) throw new InvalidOperationException("Tồn đã thay đổi từ lúc lập. Từ chối đề nghị cũ và lập lại trên số mới.");
            var next=item.Kind=="Count"?(long)item.Amount:(long)row.OnHand+item.Amount;
            if(next!=row.OnHand&&await SerialSkuAsync(row.Sku))throw new InvalidOperationException("SKU đã quản lý serial; dùng chứng từ có serial thay cho thay lượng rời.");
            if(item.Kind=="Correction"&&!await db.StockMovements.AnyAsync(x=>x.Id==item.CorrectionOfMovementId&&x.Sku==item.Sku&&x.Location==item.Location&&x.Quantity==-(long)item.Amount))throw new InvalidOperationException("Bút toán gốc không còn khớp đề nghị bù.");
            var delta=checked((int)(next-row.OnHand));
            if(context?.HttpContext?.User.Identity?.IsAuthenticated==true&&(!int.TryParse(context.HttpContext.User.FindFirst("wms-adjustment-limit")?.Value,out var limit)||Math.Abs((long)delta)>limit))throw new InvalidOperationException("Lượng điều chỉnh vượt ngưỡng duyệt được cấp cho tài khoản. Cần người có thẩm quyền phù hợp; không chia nhỏ đề nghị.");
            SetPhysicalStock(row,next);
            var movement=new StockMovement { Sku=row.Sku,Location=row.Location,Quantity=delta,Type=item.Kind=="Count"?StockMovementType.Count:StockMovementType.Adjustment,Reference="APPROVAL:"+item.Id,Reason=(item.CorrectionOfMovementId is Guid originalId?"Bù bút toán "+originalId+" | ":"")+item.Reason+" | Duyệt: "+reason.Trim() };
            db.StockMovements.Add(movement);item.MovementId=movement.Id;
        }
        item.Status=decision;item.Version++;item.ReviewedBy=Actor;item.ReviewReason=reason.Trim();item.ReviewedAt=DateTimeOffset.UtcNow;
        Audit("Inventory change reviewed",JsonSerializer.Serialize(new {item.Id,item.Status,item.Version,item.ProposedBy,item.ReviewedBy,item.Reason,item.ReviewReason,item.MovementId,item.CorrectionOfMovementId,item.EvidenceSha256}));
        await db.SaveChangesAsync();await tx.CommitAsync();return item;
    }
}
