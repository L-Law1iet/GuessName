using Server.Game;
using Server.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoomManager>();
builder.Services.AddSingleton<RoomNotifier>();
builder.Services.AddHostedService<DisconnectedPlayerCleanup>();
builder.Services.AddSignalR();

var app = builder.Build();

app.MapHub<GameHub>("/gamehub");

app.Run();

// 讓 WebApplicationFactory 可以參考進入點。
public partial class Program;
