namespace Core.Domain;

/// <summary>Одна прийнята партія: номер запису журналу, кількість і час надходження (UTC).</summary>
public sealed record StockReceipt(int Id, int Amount, DateTimeOffset ReceivedAt);
