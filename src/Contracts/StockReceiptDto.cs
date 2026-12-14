namespace Contracts;

/// <summary>Рядок журналу надходжень у відповіді API (рядок таблиці Batches назовні не віддається).</summary>
public sealed record StockReceiptDto(int Id, int Amount, DateTimeOffset ReceivedAt);
