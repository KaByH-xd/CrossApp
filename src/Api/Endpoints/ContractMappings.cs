using Contracts;
using Core.Domain;

namespace Api.Endpoints;

/// <summary>
/// Лабораторна 12, додаткове завдання 3: DTO переїхали у спільний проєкт Contracts, який не знає про Core.
/// Тому перетворення «доменна сутність → контракт» живе тут, на межі Api (раніше — статичні From у DTO).
/// Назва ToContract, а не ToDto: у Product уже є власний ToDto() — формат файлу сховища (Core.Dto).
/// </summary>
public static class ContractMappings
{
    public static ProductDto ToContract(this Product product) =>
        new(product.Id, product.Sku, product.Name, product.Unit, product.Quantity);

    public static StockReceiptDto ToContract(this StockReceipt receipt) =>
        new(receipt.Id, receipt.Amount, receipt.ReceivedAt);
}
