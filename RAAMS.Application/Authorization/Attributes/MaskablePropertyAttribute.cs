namespace RAAMS.Application.Authorization.Attributes;

[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public class MaskablePropertyAttribute : Attribute
{
    public string FieldName { get; }
    public string? EntityType { get; }

    public MaskablePropertyAttribute(string fieldName, string? entityType = null)
    {
        FieldName = fieldName;
        EntityType = entityType;
    }
}
