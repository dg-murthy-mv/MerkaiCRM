using MerkaiCRM.Domain.Entities;

namespace MerkaiCRM.Infrastructure.Tax;
public record QuoteTotals(decimal Subtotal, decimal TaxAmount, decimal Total);
public interface ITaxCalculator
{
    Task<QuoteTotals> CalculateAsync(Quote quote, CancellationToken ct = default);
}
