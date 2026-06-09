using LoopAgentAPI.Services;

var builder = WebApplication.CreateBuilder(args);


// Add services to the container
//
// .

builder.Services.AddSingleton<ICrmService, CrmService>();
builder.Services.AddSingleton<ILogTrackerService, LogTrackerService>();
builder.Services.AddScoped<IAgentService, AgentService>();

builder.Services.AddControllers();

builder.Services.AddCors(option =>
{
    option.AddPolicy("AllowNextJs",
        policy => policy.WithOrigins("http://localhost:3000")
                        .AllowAnyHeader()
                        .AllowAnyMethod());
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();
app.UseCors("AllowNextJs");
app.MapControllers();

app.Run();
