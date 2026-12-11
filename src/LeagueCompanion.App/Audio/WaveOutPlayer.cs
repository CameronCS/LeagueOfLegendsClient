using System.Runtime.InteropServices;

namespace LeagueCompanion.App.Audio;

/// <summary>
/// Plays mono 16-bit sounds through the Windows wave API. Unlike SoundPlayer (one sound per app at a time),
/// every sound gets its own output and Windows mixes them, so a click never cuts off a fanfare.
/// </summary>
internal sealed class WaveOutPlayer
{
    private const int MaxVoices = 8;
    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint WhdrDone = 0x1;

    private int _active;

    public void Play(float[] samples, double volume)
    {
        if (!OperatingSystem.IsWindows() || samples.Length == 0)
            return;

        if (Interlocked.Increment(ref _active) > MaxVoices)
        {
            Interlocked.Decrement(ref _active);
            return;
        }

        var pcm = new short[samples.Length];
        for (var i = 0; i < samples.Length; i++)
            pcm[i] = (short)(Math.Clamp(samples[i] * volume, -1, 1) * short.MaxValue);

        _ = PlayAsync(pcm);
    }

    private async Task PlayAsync(short[] pcm)
    {
        var format = new WaveFormatEx
        {
            FormatTag = 1, // PCM
            Channels = 1,
            SamplesPerSec = Synth.Rate,
            AvgBytesPerSec = Synth.Rate * 2,
            BlockAlign = 2,
            BitsPerSample = 16,
            Size = 0,
        };

        var headerSize = (uint)Marshal.SizeOf<WaveHdr>();
        var data = IntPtr.Zero;
        var header = IntPtr.Zero;
        var device = IntPtr.Zero;
        try
        {
            if (waveOutOpen(out device, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                device = IntPtr.Zero;
                return;
            }

            var bytes = pcm.Length * 2;
            data = Marshal.AllocHGlobal(bytes);
            Marshal.Copy(pcm, 0, data, pcm.Length);
            header = Marshal.AllocHGlobal((int)headerSize);
            Marshal.StructureToPtr(new WaveHdr { Data = data, BufferLength = (uint)bytes }, header, false);

            if (waveOutPrepareHeader(device, header, headerSize) != 0 || waveOutWrite(device, header, headerSize) != 0)
                return;

            // Wait for Windows to finish playing it, with a generous cap in case it never says so.
            var deadline = Environment.TickCount64 + pcm.Length * 1000L / Synth.Rate + 2000;
            while ((Marshal.PtrToStructure<WaveHdr>(header).Flags & WhdrDone) == 0 && Environment.TickCount64 < deadline)
                await Task.Delay(40).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // No wave audio on this machine: stay silent.
        }
        finally
        {
            if (device != IntPtr.Zero)
            {
                waveOutReset(device);
                if (header != IntPtr.Zero)
                    waveOutUnprepareHeader(device, header, headerSize);
                waveOutClose(device);
            }
            if (header != IntPtr.Zero)
                Marshal.FreeHGlobal(header);
            if (data != IntPtr.Zero)
                Marshal.FreeHGlobal(data);
            Interlocked.Decrement(ref _active);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr Data;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr device, uint deviceId, ref WaveFormatEx format, IntPtr callback, IntPtr instance, uint flags);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr device);
}
