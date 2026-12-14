namespace Contracts;

/// <summary>
/// Товар у відповіді API. Спільний для Api (серіалізує) і Web (десеріалізує). Окремий від Core.Dto.ProductDto:
/// той описує формат файлу сховища, і зміна файлу не повинна змінювати HTTP-відповіді.
/// Мапінг із доменної сутності — в Api (ContractMappings), бо Contracts не знає про Core.
/// </summary>
public sealed record ProductDto(string Id, string Sku, string Name, string Unit, int Quantity);
