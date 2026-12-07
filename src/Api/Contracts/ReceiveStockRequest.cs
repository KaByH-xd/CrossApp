namespace Api.Contracts;

/// <summary>
/// Лабораторна 11, варіант «Склад»: надходження партії. Amount — int?, щоб пропущене поле дало 400,
/// а не мовчазний нуль.
/// </summary>
public sealed record ReceiveStockRequest(int? Amount);
