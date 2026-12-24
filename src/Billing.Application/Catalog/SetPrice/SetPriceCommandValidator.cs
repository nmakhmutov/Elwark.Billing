using FluentValidation;

namespace Billing.Application.Catalog.SetPrice;

public sealed class SetPriceCommandValidator : AbstractValidator<SetPriceCommand>
{
    private const string BindingsField = "bindings";
    private const string ProviderRepeated = "provider_repeated";

    public SetPriceCommandValidator() =>
        RuleFor(command => command.Routes)
            .Must(routes => routes.DistinctBy(route => route.ProviderId).Count() == routes.Count)
            .WithErrorCode(ProviderRepeated)
            .OverridePropertyName(BindingsField);
}
