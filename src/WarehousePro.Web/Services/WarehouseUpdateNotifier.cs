namespace WarehousePro.Web.Services;

public sealed class WarehouseUpdateNotifier
{
    public event Action? Updated;

    public void Publish() => Updated?.Invoke();
}
