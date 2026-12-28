using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PowerShellEnhancedManager;

public class TaskSession : INotifyPropertyChanged
{
    private string _name = "新建 PowerShell 任务";
    private int _processId;
    private string _status = "未启动";
    private DateTime _createdAt = DateTime.Now;
    private DateTime? _startedAt;
    private DateTime? _endedAt;
    private bool _isPinned;
    private bool _isAdmin;
    private bool _isHistory;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get => _name; set => SetField(ref _name, value); }
    public int ProcessId { get => _processId; set => SetField(ref _processId, value); }
    public string Status { get => _status; set => SetField(ref _status, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetField(ref _createdAt, value); }
    public DateTime? StartedAt { get => _startedAt; set => SetField(ref _startedAt, value); }
    public DateTime? EndedAt { get => _endedAt; set => SetField(ref _endedAt, value); }
    public bool IsPinned { get => _isPinned; set => SetField(ref _isPinned, value); }
    public bool IsAdmin { get => _isAdmin; set => SetField(ref _isAdmin, value); }
    public bool IsHistory { get => _isHistory; set => SetField(ref _isHistory, value); }
    public ObservableCollection<CommandRecord> Records { get; set; } = new();
    public DateTime LastActivity => Records.Count == 0 ? CreatedAt : Records[^1].CreatedAt;
    public int CommandCount => Records.Count;
    public int OutputSize { get { int n = 0; foreach (var r in Records) n += (r.Output?.Length ?? 0); return n; } }
    public string LastCommand => Records.Count == 0 ? "" : Records[^1].Command;
    public double RuntimeSeconds => StartedAt == null ? 0 : ((EndedAt ?? DateTime.Now) - StartedAt.Value).TotalSeconds;
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (Equals(field, value)) return false; field = value; PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(LastActivity))); PropertyChanged?.Invoke(this, new(nameof(CommandCount))); PropertyChanged?.Invoke(this, new(nameof(OutputSize))); PropertyChanged?.Invoke(this, new(nameof(LastCommand))); PropertyChanged?.Invoke(this, new(nameof(RuntimeSeconds))); return true; }
}

public class CommandRecord : INotifyPropertyChanged
{
    private string _command = "", _output = "", _status = "等待执行", _duration = "";
    private bool _isExpanded = true;
    private DateTime _createdAt = DateTime.Now;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Command { get => _command; set => SetField(ref _command, value); }
    public string Output { get => _output; set => SetField(ref _output, value); }
    public string Status { get => _status; set => SetField(ref _status, value); }
    public string Duration { get => _duration; set => SetField(ref _duration, value); }
    public bool IsExpanded { get => _isExpanded; set => SetField(ref _isExpanded, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetField(ref _createdAt, value); }
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (Equals(field, value)) return false; field = value; PropertyChanged?.Invoke(this, new(name)); return true; }
}
