namespace DataContainer.Generated
{
    public class TemplateBase
    {
        public const int InvalidTemplateId = -1;
        public int Id { get; set; } = InvalidTemplateId;
        public string Name { get; set; }
        public bool Invalid()
        {
            return Id == InvalidTemplateId;
        }
        public virtual void Combine()
        {
        }
        public virtual void LinkTemplateReferences()
        {
        }
    }
}