using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data;
using Sift.Data.Entities;

namespace Sift.App.Services;

public class ChatCommandService : IChatCommandService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly GlobalHotkeyService _globalHotkeys;
    private readonly GameInputService _gameInput;
    private readonly List<ChatCommand> _commands = [];
    private readonly Dictionary<Guid, int> _hotkeyIds = new();
    private string _lastWhisperer = string.Empty;

    private static readonly (uint Modifiers, uint Vk)[] HotkeyDefinitions =
    [
        (GlobalHotkeyService.MOD_NONE, 0x74),
        (GlobalHotkeyService.MOD_NONE, 0x75),
        (GlobalHotkeyService.MOD_NONE, 0x76),
        (GlobalHotkeyService.MOD_NONE, 0x77),
        (GlobalHotkeyService.MOD_NONE, 0x78),
        (GlobalHotkeyService.MOD_NONE, 0x79),
        (GlobalHotkeyService.MOD_NONE, 0x7A),
        (GlobalHotkeyService.MOD_NONE, 0x7B),
        (GlobalHotkeyService.MOD_CTRL, 0x44),
        (GlobalHotkeyService.MOD_CTRL, 0x46),
        (GlobalHotkeyService.MOD_CTRL, 0x48),
    ];

    private static readonly Dictionary<string, (uint Modifiers, uint Vk)> HotkeyMap = new()
    {
        ["F5"] = (GlobalHotkeyService.MOD_NONE, 0x74),
        ["F6"] = (GlobalHotkeyService.MOD_NONE, 0x75),
        ["F7"] = (GlobalHotkeyService.MOD_NONE, 0x76),
        ["F8"] = (GlobalHotkeyService.MOD_NONE, 0x77),
        ["F9"] = (GlobalHotkeyService.MOD_NONE, 0x78),
        ["F10"] = (GlobalHotkeyService.MOD_NONE, 0x79),
        ["F11"] = (GlobalHotkeyService.MOD_NONE, 0x7A),
        ["F12"] = (GlobalHotkeyService.MOD_NONE, 0x7B),
        ["Ctrl+F"] = (GlobalHotkeyService.MOD_CTRL, 0x46),
        ["Ctrl+H"] = (GlobalHotkeyService.MOD_CTRL, 0x48),
    };

    public ChatCommandService(
        IServiceProvider serviceProvider,
        GlobalHotkeyService globalHotkeys,
        GameInputService gameInput)
    {
        _serviceProvider = serviceProvider;
        _globalHotkeys = globalHotkeys;
        _gameInput = gameInput;
    }

    public IReadOnlyList<ChatCommand> Commands => _commands;

    public IReadOnlyList<string> AvailableHotkeys { get; } =
        ["Not Set", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "Ctrl+F", "Ctrl+H"];

    public async Task LoadAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SiftDbContext>();

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS ChatCommands (
                Id TEXT PRIMARY KEY,
                CommandText TEXT NOT NULL DEFAULT '',
                AutoSend INTEGER NOT NULL DEFAULT 1,
                HotkeyBinding TEXT,
                SortOrder INTEGER NOT NULL DEFAULT 0
            )
            """);

        var entities = await db.ChatCommands.OrderBy(e => e.SortOrder).ToListAsync();

        if (entities.Count == 0)
        {
            entities = SeedDefaults();
            db.ChatCommands.AddRange(entities);
            await db.SaveChangesAsync();
        }

        foreach (var id in _hotkeyIds.Values)
            _globalHotkeys.UnregisterHotkeyById(id);
        _hotkeyIds.Clear();
        _commands.Clear();

        foreach (var e in entities)
        {
            var cmd = ToModel(e);
            _commands.Add(cmd);
            RegisterHotkey(cmd);
        }
    }

    public async Task AddAsync(ChatCommand command)
    {
        command.SortOrder = _commands.Count > 0 ? _commands.Max(c => c.SortOrder) + 1 : 0;
        _commands.Add(command);

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SiftDbContext>();
        db.ChatCommands.Add(ToEntity(command));
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid id)
    {
        UnregisterHotkey(id);
        _commands.RemoveAll(c => c.Id == id);

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SiftDbContext>();
        var entity = await db.ChatCommands.FindAsync(id.ToString());
        if (entity is not null)
        {
            db.ChatCommands.Remove(entity);
            await db.SaveChangesAsync();
        }
    }

    public async Task UpdateAsync(ChatCommand command)
    {
        var idx = _commands.FindIndex(c => c.Id == command.Id);
        if (idx >= 0) _commands[idx] = command;

        UnregisterHotkey(command.Id);
        RegisterHotkey(command);

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SiftDbContext>();
        var entity = await db.ChatCommands.FindAsync(command.Id.ToString());
        if (entity is not null)
        {
            entity.CommandText = command.CommandText;
            entity.AutoSend = command.AutoSend;
            entity.HotkeyBinding = command.HotkeyBinding;
            entity.SortOrder = command.SortOrder;
            await db.SaveChangesAsync();
        }
    }

    public void Execute(ChatCommand command)
    {
        var text = ResolveVariables(command.CommandText);
        System.Diagnostics.Debug.WriteLine($"[ChatCommand] Executing: {text} (autoSend={command.AutoSend})");
        _ = _gameInput.SendChatCommandAsync(text, command.AutoSend);
    }

    public void SetLastWhisperer(string name) => _lastWhisperer = name;

    private string ResolveVariables(string text)
    {
        if (text.Contains("@last", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(_lastWhisperer))
        {
            text = text.Replace("@last", _lastWhisperer, StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    private void RegisterHotkey(ChatCommand command)
    {
        if (string.IsNullOrEmpty(command.HotkeyBinding) || command.HotkeyBinding == "Not Set")
            return;

        if (!HotkeyMap.TryGetValue(command.HotkeyBinding, out var entry))
            return;

        var id = _globalHotkeys.RegisterHotkey(entry.Modifiers, entry.Vk, () => Execute(command));
        if (id > 0)
        {
            _hotkeyIds[command.Id] = id;
            System.Diagnostics.Debug.WriteLine($"[ChatCommand] Registered hotkey {command.HotkeyBinding} for '{command.CommandText}' (id={id})");
        }
        else
        {
            System.Diagnostics.Debug.WriteLine($"[ChatCommand] FAILED to register hotkey {command.HotkeyBinding} for '{command.CommandText}'");
        }
    }

    private void UnregisterHotkey(Guid commandId)
    {
        if (_hotkeyIds.Remove(commandId, out var hotkeyId))
            _globalHotkeys.UnregisterHotkeyById(hotkeyId);
    }

    private static List<ChatCommandEntity> SeedDefaults() =>
    [
        new() { Id = Guid.NewGuid().ToString(), CommandText = "/hideout", AutoSend = true, HotkeyBinding = "F5", SortOrder = 0 },
        new() { Id = Guid.NewGuid().ToString(), CommandText = "/exit", AutoSend = true, SortOrder = 1 },
        new() { Id = Guid.NewGuid().ToString(), CommandText = "@last ty", AutoSend = true, SortOrder = 2 },
        new() { Id = Guid.NewGuid().ToString(), CommandText = "/invite @last", AutoSend = true, SortOrder = 3 },
        new() { Id = Guid.NewGuid().ToString(), CommandText = "/tradewith @last", AutoSend = true, SortOrder = 4 },
        new() { Id = Guid.NewGuid().ToString(), CommandText = "/hideout @last", AutoSend = true, SortOrder = 5 },
    ];

    private static ChatCommand ToModel(ChatCommandEntity e) => new()
    {
        Id = Guid.Parse(e.Id),
        CommandText = e.CommandText,
        AutoSend = e.AutoSend,
        HotkeyBinding = e.HotkeyBinding,
        SortOrder = e.SortOrder,
    };

    private static ChatCommandEntity ToEntity(ChatCommand c) => new()
    {
        Id = c.Id.ToString(),
        CommandText = c.CommandText,
        AutoSend = c.AutoSend,
        HotkeyBinding = c.HotkeyBinding,
        SortOrder = c.SortOrder,
    };
}
