using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Tests;

public class InventoryRulesTests
{
    [Fact]
    public void Atp_excludes_quarantine_reservations_and_buffer()
    {
        var row = new InventoryBalance { Sku = "SKU-1", Product = "Test", Location = "A-01", OnHand = 20, Reserved = 6, Quarantine = 3 };
        Assert.Equal(9, WmsService.Atp(row, 2));
    }

    [Fact]
    public void Atp_is_never_negative()
    {
        var row = new InventoryBalance { Sku = "SKU-1", Product = "Test", Location = "A-01", OnHand = 2, Reserved = 2, Quarantine = 1 };
        Assert.Equal(0, WmsService.Atp(row, 2));
    }
}
