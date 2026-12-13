using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Contracts;
namespace NexusOms.WmsRma.Api.Services;
public partial class WmsService
{
    public static string[] SerialKeys(string? raw)
    {
        if(raw?.Length>161000)throw new InvalidOperationException("Danh sách serial vượt kích thước cho phép.");
        var values=(raw??"").Split(new[]{'\n','\r',',',';'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(x=>x.ToUpperInvariant()).ToArray();
        if(values.Length>1000||values.Any(x=>x.Length is <1 or >160)||values.Distinct(StringComparer.Ordinal).Count()!=values.Length)throw new InvalidOperationException("Serial phải duy nhất, tối đa 160 ký tự/mã và 1.000 mã/phiếu.");
        return values;
    }
    public async Task<bool> SerialSkuAsync(string sku)=>await db.CatalogItems.AnyAsync(x=>x.Sku==sku&&x.SerialRequired)||await db.SerialStocks.IgnoreQueryFilters().AnyAsync(x=>x.Sku==sku);
    private void TraceSerial(string key,WorkOrder? work,string action,string detail,string? reference=null)=>db.SerialTraces.Add(new SerialTrace{SerialKey=key,WorkOrderId=work?.Id,Reference=reference??work?.Reference??"",Action=action,Detail=detail,Actor=Actor});
    private async Task EnsureNoReturnClaimAsync(string[] keys,Guid? except=null)
    {
        // Active returns are small in this prototype; a normalized claim index can replace this lookup if volume grows.
        var raw=await db.WorkOrders.IgnoreQueryFilters().Where(x=>x.Kind==WorkKind.Rma&&x.StockHold==WorkStockHold.Quarantined&&x.Id!=except).Select(x=>x.Serial).ToListAsync();
        if(raw.Any(x=>SerialKeys(x).Intersect(keys,StringComparer.Ordinal).Any()))throw new InvalidOperationException("Serial đã có hồ sơ hoàn đang giữ cách ly. Không nhận trùng.");
    }
    private async Task RegisterReceiptSerialsAsync(WorkOrder item,TransitionRequest request)
    {
        var required=item.SerialRequired||item.ProcurementSerialRequired||!string.IsNullOrWhiteSpace(item.Serial)||await SerialSkuAsync(item.Sku);
        var keys=SerialKeys(string.Join("\n",request.AcceptedSerials??[]));var accepted=request.CountedQuantity!.Value-request.RejectedQuantity!.Value;
        if(!required&&keys.Length==0)return;
        if(keys.Length!=accepted)throw new InvalidOperationException("Hàng quản lý serial cần đủ một serial cho mỗi đơn vị đạt QC.");
        await EnsureNoReturnClaimAsync(keys);
        if(await db.SerialStocks.IgnoreQueryFilters().AnyAsync(x=>keys.Contains(x.SerialKey)))throw new InvalidOperationException("Serial đã tồn tại trong chuỗi nhận/xuất/hoàn; không nhận thành hàng mới.");
        item.SerialRequired=true;item.Serial=string.Join("\n",keys);
        foreach(var key in keys){db.SerialStocks.Add(new SerialStock{SerialKey=key,Sku=item.Sku,Location=item.Location,State="Receiving",ActiveWorkOrderId=item.Id,ReceiptWorkOrderId=item.Id});TraceSerial(key,item,"ReceiptQcAccepted","Chờ cất hàng; chưa bán được.");}
    }
    private async Task ReserveDeliverySerialsAsync(WorkOrder item)
    {
        if(!item.SerialRequired&&!await SerialSkuAsync(item.Sku))return;
        var keys=SerialKeys(item.Serial);if(keys.Length!=item.Quantity)throw new InvalidOperationException("SKU quản lý serial: khai báo đủ serial trước khi lấy hàng.");
        var units=await db.SerialStocks.Where(x=>keys.Contains(x.SerialKey)).ToListAsync();
        if(units.Count!=keys.Length||units.Any(x=>x.Sku!=item.Sku||x.Location!=item.Location||x.State!="InStock"))throw new InvalidOperationException("Serial không đúng SKU/vị trí hoặc đã được giữ cho phiếu khác.");
        item.SerialRequired=true;
        foreach(var unit in units){unit.State="Reserved";unit.ActiveWorkOrderId=item.Id;unit.Version++;TraceSerial(unit.SerialKey,item,"Reserved","Giữ serial cho dòng xuất.");}
    }
    private async Task<bool> ScanSerialAsync(WorkOrder item,string code,string? location)
    {
        if(item.Kind!=WorkKind.Delivery||!item.SerialRequired&&!await SerialSkuAsync(item.Sku))return false;
        if(item.Status!=WorkStatus.Picking)throw new InvalidOperationException("Cần bắt đầu lấy hàng trước khi quét serial.");
        var key=SerialKeys(code);if(key.Length!=1)throw new InvalidOperationException("Mỗi lượt quét một serial.");
        var unit=await db.SerialStocks.SingleOrDefaultAsync(x=>x.SerialKey==key[0]);
        if(unit is null||unit.ActiveWorkOrderId!=item.Id||unit.State!="Reserved"||unit.Sku!=item.Sku||unit.Location!=item.Location)throw new InvalidOperationException("Serial không khớp phiếu giữ tồn hoặc vị trí lấy hàng.");
        var scanned=JsonSerializer.Deserialize<HashSet<string>>(item.ScannedSerialsJson)??[];
        if(scanned.Add(key[0]))TraceSerial(key[0],item,"Scanned","Đúng serial và vị trí "+item.Location);
        item.ScannedSerialsJson=JsonSerializer.Serialize(scanned);item.ScanVerified=scanned.Count==item.Quantity;item.SerialRequired=true;return true;
    }
    private async Task CheckReturnSerialsAsync(WorkOrder item)
    {
        if(!item.SerialRequired&&!await SerialSkuAsync(item.Sku)&&string.IsNullOrWhiteSpace(item.Serial))return;
        item.SerialRequired=true;var keys=SerialKeys(item.Serial);if(keys.Length!=item.Quantity)throw new InvalidOperationException("Hàng hoàn quản lý serial cần đủ serial thực nhận.");
        await EnsureNoReturnClaimAsync(keys,item.Id);
        var units=await db.SerialStocks.Where(x=>keys.Contains(x.SerialKey)).ToListAsync();
        var valid=units.Count==keys.Length&&units.All(x=>x.State=="Shipped"&&x.Sku==item.Sku&&x.LastDeliveryReference==item.Reference);
        if(!valid)
        {
            item.SerialIssue="Serial/SKU không khớp lần xuất của đơn gốc. Giữ điều tra và cách ly; không nhập lại hàng bán.";
            foreach(var key in keys)TraceSerial(key,item,"ReturnMismatch",item.SerialIssue);
            return;
        }
        foreach(var unit in units){unit.State="Quarantined";unit.Location=item.Location;unit.ActiveWorkOrderId=item.Id;unit.Version++;TraceSerial(unit.SerialKey,item,"ReturnReceived","Đối chiếu đúng đơn xuất; giữ cách ly chờ QC.");}
    }
    private async Task CompleteSerialMovementAsync(WorkOrder item,WorkStatus status)
    {
        if(!item.SerialRequired)return;
        var keys=SerialKeys(item.Serial);
        var units=await db.SerialStocks.Where(x=>keys.Contains(x.SerialKey)&&x.ActiveWorkOrderId==item.Id).ToListAsync();
        if(item.SerialIssue is not null)
        {
            if(status==WorkStatus.Restocked)throw new InvalidOperationException(item.SerialIssue);
            foreach(var key in keys)TraceSerial(key,item,"MismatchedReturnClosed","Hàng sai serial ra khỏi tồn cách ly; không đổi chuỗi serial gốc.");return;
        }
        if(units.Count!=item.Quantity)throw new InvalidOperationException("Chuỗi serial không đủ để ghi movement.");
        if(status==WorkStatus.HandedOver&&(JsonSerializer.Deserialize<string[]>(item.ScannedSerialsJson)?.Length!=item.Quantity||units.Any(x=>x.State!="Reserved")))throw new InvalidOperationException("Chưa quét đủ serial hoặc serial đã đổi trạng thái.");
        if(status==WorkStatus.PutAway&&units.Any(x=>x.State!="Receiving")||status is WorkStatus.Restocked or WorkStatus.Disposed&&units.Any(x=>x.State!="Quarantined"))throw new InvalidOperationException("Trạng thái serial không phù hợp với movement.");
        foreach(var unit in units)
        {
            unit.State=status switch{WorkStatus.HandedOver=>"Shipped",WorkStatus.Disposed=>"Disposed",_=>"InStock"};unit.ActiveWorkOrderId=null;unit.Location=item.Location;unit.Version++;
            if(status==WorkStatus.HandedOver){unit.LastDeliveryReference=item.Reference;unit.LastDeliveryWorkOrderId=item.Id;}
            TraceSerial(unit.SerialKey,item,status.ToString(),"Trạng thái serial: "+unit.State);
        }
    }
    private async Task ReleaseSerialReservationAsync(WorkOrder item)
    {
        var units=await db.SerialStocks.Where(x=>x.ActiveWorkOrderId==item.Id).ToListAsync();
        if(units.Any(x=>x.State!="Reserved"))throw new InvalidOperationException("Serial đã nhận vật lý; không hủy phiếu để xóa chuỗi tồn.");
        foreach(var unit in units){unit.State="InStock";unit.ActiveWorkOrderId=null;unit.Version++;TraceSerial(unit.SerialKey,item,"ReservationReleased","Hủy phiếu, giải phóng serial.");}
    }
    private async Task TransferSerialsAsync(TransferRequest request,string reference)
    {
        if(!await SerialSkuAsync(request.Sku))return;
        var keys=SerialKeys(string.Join("\n",request.Serials??[]));if(keys.Length!=request.Quantity)throw new InvalidOperationException("Điều chuyển SKU quản lý serial cần đủ mã thực chuyển.");
        var units=await db.SerialStocks.Where(x=>keys.Contains(x.SerialKey)).ToListAsync();
        if(units.Count!=keys.Length||units.Any(x=>x.Sku!=request.Sku||x.Location!=request.From||x.State!="InStock"))throw new InvalidOperationException("Serial không có sẵn tại vị trí nguồn.");
        foreach(var unit in units){unit.Location=request.To;unit.Version++;TraceSerial(unit.SerialKey,null,"Transferred",request.From+" -> "+request.To,reference);}
    }
}
