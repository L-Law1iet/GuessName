using Server.Game;
using Server.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoomManager>();
builder.Services.AddSingleton<RoomNotifier>();
builder.Services.AddHostedService<DisconnectedPlayerCleanup>();
builder.Services.AddHostedService<TimeLimitMonitor>();
builder.Services.AddSignalR();

var app = builder.Build();

// 正式環境由後端直接提供前端檔案；開發時由 Vite 提供，wwwroot 不存在。
if (Directory.Exists(app.Environment.WebRootPath))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.MapHub<GameHub>("/gamehub");

app.Run();

// 讓 WebApplicationFactory 可以參考進入點。
public partial class Program;
