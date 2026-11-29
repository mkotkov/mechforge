namespace MechForge.Core.Contracts;

public sealed class InMemoryRepository<T> : IRepository<T> where T : class
{
    private readonly List<T> _items = [];

    public void Add(T item) => _items.Add(item ?? throw new ArgumentNullException(nameof(item)));
    public bool Remove(T item) => _items.Remove(item);
    public IReadOnlyCollection<T> GetAll() => _items.AsReadOnly();
}
