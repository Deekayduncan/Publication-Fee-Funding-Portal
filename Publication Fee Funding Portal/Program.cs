using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Publication_Fee_Funding_Portal;
using Service;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddJsonFile(
    Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "secrets.json")),
    optional: false,
    reloadOnChange: true);

builder.Services.AddPortal(builder.Configuration);
builder.Services.AddHostedService<ReminderWorker>();

await builder.Build().RunAsync();
