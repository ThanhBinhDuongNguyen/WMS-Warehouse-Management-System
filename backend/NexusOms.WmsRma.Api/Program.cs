using Prototype.Access;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using NexusOms.WmsRma.Api.Security;
using NexusOms.WmsRma.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options => options.JsonSerializerOptions.MaxDepth = 32);
builder.Services.AddDbContext<WmsDbContext>(options => options.UseSqlite(builder.Configuration.GetConnectionString("WmsDb")));
builder.Services.AddScoped<WmsService>();
builder.Services.AddHttpClient("procurement-h02", client => client.Timeout = TimeSpan.FromSeconds(12))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHostedService<ProcurementQcDelivery>();
builder.Services.AddHttpContextAccessor();
builder.AddWmsSecurity();
builder.Services.AddScoped<AccountWorkAccessFilter>();
builder.Services.AddControllers(options=>options.Filters.AddService<AccountWorkAccessFilter>()).AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(options => options.AddPolicy("frontend", policy => policy.WithOrigins("http://localhost:3214", "http://localhost:3000").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 10_000_000;
});
builder.AddModuleAccess();
var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/internal"))
            context.Response.Headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    await next();
});
app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseRouting();
app.UseCors("frontend");

app.UseWhen(context => context.Request.Path != "/health", branch => branch.UseHttpsRedirection());

app.UseRateLimiter();
app.UseAuthentication(); app.UsePrototypeAccess();
app.UseAuthorization();

app.MapGet("/health", async (WmsDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));
app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<WmsDbContext>();
    db.Database.Migrate();
    if (app.Environment.IsDevelopment() && !db.InventoryBalances.Any())
    {
        db.InventoryBalances.AddRange(
            new InventoryBalance { Sku = "NXS-EAR-001", Product = "Tai nghe Nexus Air", Location = "A-01-02", OnHand = 124, Reserved = 6, Quarantine = 2, ReorderLevel = 40 },
            new InventoryBalance { Sku = "NXS-HOM-014", Product = "Đèn bàn Lumi", Location = "B-03-01", OnHand = 36, Reserved = 3, Quarantine = 0, ReorderLevel = 30 },
            new InventoryBalance { Sku = "NXS-CBL-008", Product = "Cáp USB-C 1m", Location = "A-02-04", OnHand = 240, Reserved = 12, Quarantine = 0, ReorderLevel = 80 });
        db.SaveChanges();
    }
    if (app.Environment.IsDevelopment() && !db.WorkOrders.Any())
    {
        db.WorkOrders.AddRange(
            new WorkOrder { Code = "WH/IN/00048", Kind = WorkKind.Receipt, Status = WorkStatus.QcPending, Partner = "Công ty An Phú", Reference = "PO-2026-0118", Owner = "Mai Anh", Location = "Dock D-02", Sku = "NXS-EAR-001", Quantity = 48, Note = "2 kiện chờ kiểm seal" },
            new WorkOrder { Code = "WH/IN/00049", Kind = WorkKind.Receipt, Status = WorkStatus.Scheduled, Partner = "Lumi Home", Reference = "PO-2026-0120", Owner = "Quang Minh", Location = "Dock D-01", Sku = "NXS-EAR-001", Quantity = 120, Note = "ASN đã xác nhận" },
            new WorkOrder { Code = "WH/OUT/00001", Kind = WorkKind.Delivery, Status = WorkStatus.Picking, Partner = "TikTok Shop", Reference = "SO-2026-0841", Owner = "Đức Long", Location = "A-02-04", Sku = "NXS-CBL-008", Quantity = 6, Note = "Hạn bàn giao 11:00" },
            new WorkOrder { Code = "RMA/00001", Kind = WorkKind.Rma, Status = WorkStatus.QcHold, Partner = "TikTok Shop", Reference = "SO-2026-0792", Owner = "Hà My", Location = "Return-QA", Sku = "NXS-EAR-001", Quantity = 1, Note = "Sai serial, chờ duyệt xử lý" });
        db.SaveChanges();
    }
}

if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DemoData:Enabled"))
    using (var demoScope = app.Services.CreateScope()) {var demoDb=demoScope.ServiceProvider.GetRequiredService<WmsDbContext>();await UiDemoSeed.InitializeAsync(demoDb);await RmaFinanceDemoSeed.InitializeAsync(demoDb,builder.Configuration);}
app.Run();

public partial class Program { }
