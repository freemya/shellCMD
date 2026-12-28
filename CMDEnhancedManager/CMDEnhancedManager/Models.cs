using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CMDEnhancedManager;

public sealed class TaskSession : INotifyPropertyChanged
{
    private string _name = "CMD 任务";
    private int _processId;
    private string _status = "正在启动";
    private DateTime _createdAt = DateTime.Now;
    private DateTime? _startedAt;
    private DateTime? _endedAt;
    private bool _isPinned;
    private bool _isAdmin;
    private bool _isHistory;

    public event PropertyChangedEventHandler? PropertyChanged;
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get => _name; set => SetField(ref _name, value); }
    public int ProcessId { get => _processId; set => SetField(ref _processId, value); }
    public string Status { get => _status; set => SetField(ref _status, value); }

    public DateTime CreatedAt
    {
        get => _createdAt;
        set { if (SetField(ref _createdAt, value)) OnPropertyChanged(nameof(LastActivity)); }
    }

    public DateTime? StartedAt
    {
        get => _startedAt;
        set
        {
            if (SetField(ref _startedAt, value))
            {
                OnPropertyChanged(nameof(RuntimeSeconds));
                OnPropertyChanged(nameof(LastActivity));
            }
        }
    }

    public DateTime? EndedAt
    {
        get => _endedAt;
        set { if (SetField(ref _endedAt, value)) OnPropertyChanged(nameof(RuntimeSeconds)); }
    }

    public bool IsPinned { get => _isPinned; set => SetField(ref _isPinned, value); }
    public bool IsAdmin { get => _isAdmin; set => SetField(ref _isAdmin, value); }
    public bool IsHistory { get => _isHistory; set => SetField(ref _isHistory, value); }
    public ObservableCollection<CommandRecord> Records { get; set; } = new();

    public DateTime LastActivity => Records.Count > 0 ? Records[^1].CreatedAt : StartedAt ?? CreatedAt;
    public int CommandCount => Records.Count;
    public long OutputSize
    {
        get
        {
            long size = 0;
            foreach (var record in Records) size += record.Output?.Length ?? 0;
            return size;
        }
    }
    public string LastCommand => Records.Count > 0 ? Records[^1].Command : string.Empty;
    public double RuntimeSeconds => StartedAt == null ? 0 : Math.Max(0, ((EndedAt ?? DateTime.Now) - StartedAt.Value).TotalSeconds);

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        if (propertyName == nameof(Status) || propertyName == nameof(ProcessId) ||
            propertyName == nameof(StartedAt) || propertyName == nameof(EndedAt))
        {
            OnPropertyChanged(nameof(LastActivity));
            OnPropertyChanged(nameof(RuntimeSeconds));
        }
        return true;
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class CommandRecord : INotifyPropertyChanged
{
    private string _command = string.Empty;
    private string _output = string.Empty;
    private string _status = "等待执行";
    private string _duration = "00:00:00.000";
    private bool _isExpanded = true;
    private DateTime _createdAt = DateTime.Now;

    public event PropertyChangedEventHandler? PropertyChanged;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Command { get => _command; set => SetField(ref _command, value); }
    public string Output { get => _output; set => SetField(ref _output, value); }
    public string Status { get => _status; set => SetField(ref _status, value); }
    public string Duration { get => _duration; set => SetField(ref _duration, value); }
    public bool IsExpanded { get => _isExpanded; set => SetField(ref _isExpanded, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetField(ref _createdAt, value); }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
