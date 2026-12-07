using System.ComponentModel;
using FrameBench.Common;

namespace FrameBench.Common;

/// <summary>기존 화면의 바인딩 이름을 모의 운용 상태와 연결한다.</summary>
internal class ObservableBindingState : CustomTypeDescriptor, INotifyPropertyChanged
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BoundValue> _properties = new(StringComparer.Ordinal);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>저장된 화면 상태를 조회하고 없으면 지정한 기본값을 반환한다.</summary>
    public T Read<T>(string name, T fallback) => _values.TryGetValue(name, out object? value) && value is T typed
        ? typed : fallback;

    /// <summary>화면 상태를 갱신하고 해당 WPF 바인딩만 다시 표시한다.</summary>
    public void Set(string name, object? value)
    {
        if (_values.TryGetValue(name, out var old) && Equals(old, value))
        {
            return;
        }

        _values[name] = value;
        _properties.TryAdd(name, new BoundValue(name));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>기존 버튼의 명령 이름에 현재 앱의 조작을 연결한다.</summary>
    public void Register(string name, Func<Task> execute, Action<Exception> notify) =>
        Set(name, new AsyncRelayCommand(execute, notify));

    /// <summary>현재 화면에서 사용하는 바인딩 속성 목록을 반환한다.</summary>
    public override PropertyDescriptorCollection GetProperties() => new(_properties.Values.ToArray(), true);

    /// <summary>특성에 관계없이 기존 WPF 화면에 같은 바인딩 목록을 제공한다.</summary>
    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => GetProperties();

    /// <summary>바인딩 속성의 읽기와 쓰기를 현재 화면 모델에 전달한다.</summary>
    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;

    private sealed class BoundValue(string name) : PropertyDescriptor(name, null)
    {
        public override Type ComponentType => typeof(ObservableBindingState);

        public override Type PropertyType => typeof(object);

        public override bool IsReadOnly => false;

        public override bool CanResetValue(object component) => false;

        public override object? GetValue(object? component) => (component as ObservableBindingState)?.Read<object?>(Name, null);

        public override void ResetValue(object component) { }

        public override void SetValue(object? component, object? value) => (component as ObservableBindingState)?.Set(Name, value);

        public override bool ShouldSerializeValue(object component) => false;
    }

}
