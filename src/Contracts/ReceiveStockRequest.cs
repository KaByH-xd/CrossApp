namespace Contracts;

/// <summary>
/// Надходження партії (варіант «Склад»). Amount — int?, щоб пропущене поле дало 400, а не мовчазний нуль.
/// </summary>
public sealed record ReceiveStockRequest(int? Amount);
