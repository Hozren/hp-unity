namespace Hp2.Player
{
    public interface IMapCheckpoint
    {
        string CaptureCheckpoint();
        void RestoreCheckpoint(string data);
    }
}
