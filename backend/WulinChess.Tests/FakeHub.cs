using Microsoft.AspNetCore.SignalR;
using WulinChess.Api.Hubs;

namespace WulinChess.Tests;

/// <summary>記下送出事件的假 SignalR。</summary>
internal sealed class FakeHub : IHubContext<GameHub>, IHubClients, IClientProxy, IGroupManager
{
    public List<(string Method, object? Argument)> Sent { get; } = new();

    public IHubClients Clients => this;
    public IGroupManager Groups => this;

    public IClientProxy All => this;
    public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
    public IClientProxy Client(string connectionId) => this;
    IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => this;
    public IClientProxy Group(string groupName) => this;
    public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
    IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) => this;
    public IClientProxy User(string userId) => this;
    public IClientProxy Users(IReadOnlyList<string> userIds) => this;

    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        Sent.Add((method, args.FirstOrDefault()));
        return Task.CompletedTask;
    }

    public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
