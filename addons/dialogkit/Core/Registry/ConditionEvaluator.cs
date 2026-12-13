namespace DialogKit.Core;

/// <summary>Evaluates condition trees by dispatching leaves to registered handlers, with short-circuiting.</summary>
public sealed class ConditionEvaluator : IConditionEvaluator
{
    private readonly IHandlerRegistry _registry;

    public ConditionEvaluator(IHandlerRegistry registry) => _registry = registry;

    public bool Evaluate(ConditionExpr? expression, DialogContext context)
    {
        switch (expression)
        {
            case null:
                return true;
            case AllCondition all:
                foreach (var item in all.Items)
                    if (!Evaluate(item, context)) return false;
                return true;
            case AnyCondition any:
                foreach (var item in any.Items)
                    if (Evaluate(item, context)) return true;
                return false;
            case NotCondition not:
                return !Evaluate(not.Item, context);
            case LeafCondition leaf:
                var handler = _registry.GetCondition(leaf.Type) ?? throw new UnknownHandlerException("condition", leaf.Type);
                return handler.Evaluate(leaf.Params, context);
            default:
                throw new DialogException($"Unsupported condition expression {expression.GetType().Name}.");
        }
    }
}
