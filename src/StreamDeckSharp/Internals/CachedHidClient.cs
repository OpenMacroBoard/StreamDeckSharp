using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System.Threading;
using System.Threading.Tasks;

namespace StreamDeckSharp.Internals;

internal class CachedHidClient : BasicHidClient
{
    private readonly Task writerTask;
    private readonly ConcurrentBufferedQueue<int, byte[]> imageQueue;

    public CachedHidClient(
        IStreamDeckHid deckHid,
        BoardLayout layout,
        IStreamDeckHidComDriver hidComDriver,
        IJpegEncoder jpegEncoder
    )
        : base(deckHid, layout, hidComDriver, jpegEncoder)
    {
        imageQueue = new();
        writerTask = StartBitmapWriterTask();
    }

    protected override void SendPayload(int hardwareDisplayId, byte[] payload)
    {
        ThrowIfAlreadyDisposed();
        imageQueue.Add(hardwareDisplayId, payload);
    }

    protected override void Shutdown()
    {
        imageQueue.CompleteAdding();
        writerTask.Wait();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        imageQueue.Dispose();
    }

    private Task StartBitmapWriterTask()
    {
        void BackgroundAction()
        {
            while (true)
            {
                var (success, displayId, payload) = imageQueue.Take();

                if (!success)
                {
                    // image queue completed
                    break;
                }

                WritePayload(displayId, payload);
            }
        }

        return Task.Factory.StartNew(
            BackgroundAction,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );
    }
}
