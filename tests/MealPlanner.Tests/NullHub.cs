using System.Reflection;
using MealPlanner.Api.Common.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace MealPlanner.Tests;

/// <summary>A <see cref="ListNotifier"/> whose hub sends nothing, for tests of handlers that notify the app.</summary>
public static class NullHub
{
    public static ListNotifier Notifier() => new(Create<IHubContext<ShoppingListHub>>());

    private static T Create<T>() where T : class => DispatchProxy.Create<T, Proxy>();

    /// <summary>Answers every call: tasks complete, interfaces get another proxy, anything else its default.</summary>
    public class Proxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var type = method!.ReturnType;
            if (type == typeof(Task)) return Task.CompletedTask;
            if (type.IsInterface)
                return typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create), 2, [])!
                    .MakeGenericMethod(type, typeof(Proxy)).Invoke(null, null);
            return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
        }
    }
}
