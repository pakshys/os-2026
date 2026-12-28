namespace RealVirtualMachine.Mos;

public class ResourceElement(int senderId, int? receiverId = null, ResourceData? data = null)
{
    public int SenderId { get; } = senderId;
    public int? ReceiverId { get; } = receiverId;
    public ResourceData? Data { get; } = data;
}