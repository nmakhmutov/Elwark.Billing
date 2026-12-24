using System.Reflection;
using Mediator;
using Xunit;

namespace Billing.Application.Tests;

public sealed class MessageArchitectureTests
{
    private static readonly Assembly Application = typeof(IUnitOfWork).Assembly;

    [Fact]
    public void Messages_DeclaredInApplication_HaveOneInternalHandlerWithMatchingContract()
    {
        var messages = Application.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .Where(type => type.IsAssignableTo(typeof(ICommand)) || type.GetInterfaces().Any(IsMessage))
            .ToArray();

        Assert.NotEmpty(messages);
        Assert.All(messages, AssertMessageContract);
    }

    private static void AssertMessageContract(Type message)
    {
        Assert.True(message.IsPublic && message.IsSealed, message.FullName);
        Assert.NotNull(message.GetMethod("<Clone>$"));
        var contract = Assert.Single(message.GetInterfaces(), IsMessage);
        var definition = contract.GetGenericTypeDefinition();
        var query = definition == typeof(IQuery<>);
        var stream = definition == typeof(IStreamCommand<>);
        var response = contract.GenericTypeArguments[0];
        var handlerDefinition = query ? typeof(IQueryHandler<,>)
            : stream ? typeof(IStreamCommandHandler<,>) : typeof(ICommandHandler<,>);
        var handlerContract = handlerDefinition.MakeGenericType(message, response);
        var handler = Assert.Single(Application.GetTypes(), type => type.IsClass && !type.IsAbstract
            && handlerContract.IsAssignableFrom(type));
        var handle = handler.GetMethod("Handle", [message, typeof(CancellationToken)]);
        Assert.NotNull(handle);
        Assert.True(response.IsGenericType, message.FullName);
        Assert.Equal(typeof(Result<>), response.GetGenericTypeDefinition());
        var payload = response.GetGenericArguments()[0];
        Assert.False(typeof(Failure).IsAssignableFrom(payload), message.FullName);
        Assert.False(payload.IsGenericType && payload.GetGenericTypeDefinition() == typeof(Result<>), message.FullName);

        Assert.True(handler.IsNotPublic && handler.IsSealed, handler.FullName);
        Assert.Equal(message.Namespace, handler.Namespace);
        Assert.EndsWith(query ? "Query" : "Command", message.Name);
        Assert.Equal(message.Name + "Handler", handler.Name);
        var parameters = handle.GetParameters();
        Assert.Equal(query ? "query" : "command", parameters[0].Name);
        Assert.Equal("cancellationToken", parameters[1].Name);

        var dependencies = handler.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .ToArray();
        Assert.DoesNotContain(dependencies, typeof(ISender).IsAssignableFrom);
        if (query)
            Assert.DoesNotContain(dependencies, type => type == typeof(IUnitOfWork)
                || type.Name.EndsWith("Repository", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationReferences_OuterLayers_AreExcluded()
    {
        var prefix = Application.GetName().Name![..^".Application".Length];
        string[] forbidden =
        [
            prefix + ".Infrastructure", prefix + ".Api", prefix + ".Worker", prefix + ".Cli", prefix + ".Desktop",
            "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql", "Fido2",
            "Microsoft.Data.SqlClient", "Microsoft.Data.Sqlite", "System.Data.SqlClient", "Dapper"
        ];
        var references = Application.GetReferencedAssemblies().Select(reference => reference.Name!);

        Assert.DoesNotContain(references, name =>
            forbidden.Any(part => name.StartsWith(part, StringComparison.OrdinalIgnoreCase)));
    }

    internal static bool IsMessage(Type type) =>
        type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(ICommand<>)
            || type.GetGenericTypeDefinition() == typeof(IQuery<>)
            || type.GetGenericTypeDefinition() == typeof(IStreamCommand<>));
}
