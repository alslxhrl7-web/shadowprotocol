// 무전 말소리 미리듣기(2026-12-15): 유니티 없이 RadioVoiceSynth로 WAV를 만든다.
// 빌드·실행: bash Tools/RadioVoicePreview/build.sh  → Tools/RadioVoicePreview/out/*.wav
using System;
using System.IO;
using ShadowProtocol.Audio;

static class Program
{
    static readonly (VoiceKind kind, string name, string text, float sec)[] Lines =
    {
        (VoiceKind.Mother, "mother_intro1", "7번 창고 앞이지? 거기가 그 야드야. 아침 9시 전에 기록 가져와.", 5f),
        (VoiceKind.Mother, "mother_intro2", "경비조는 그날 밤 그대로야. 돈 받고 입 닫은 놈들. 길을 막으면… 네가 정해.", 5.5f),
        (VoiceKind.Mother, "mother_kill3", "셋. ……나도 세고 있어.", 3.5f),
        (VoiceKind.Mother, "mother_reveal", "40년 전 금고 앞에서 나는 칼을 썼어. 그래서 너한테는 시키지도, 말리지도 못해.", 6f),
        (VoiceKind.Argus, "argus_intro", "야간 경계 시작. 무장 경비 6명 배치. 침입체 분석 가동.", 4.5f),
        (VoiceKind.Argus, "argus_98", "경고. 침입체 재분석. 확신도 98%.", 4.5f),
        (VoiceKind.Guard, "guard_chatter", "애 수술비가 그 돈에서 나왔어. ……나더러 어쩌라고.", 5f),
        (VoiceKind.Self, "ghost_reveal", "……사고가 아니었네.", 3.5f),
    };

    static void Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : "out";
        Directory.CreateDirectory(dir);
        foreach (var l in Lines)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var data = RadioVoiceSynth.Render(l.text, l.kind, l.sec);
            sw.Stop();
            string path = Path.Combine(dir, l.name + ".wav");
            WriteWav(path, data, RadioVoiceSynth.SampleRate);
            double rms = 0, peak = 0;
            foreach (var x in data) { rms += x * x; peak = Math.Max(peak, Math.Abs(x)); }
            rms = Math.Sqrt(rms / data.Length);
            Console.WriteLine($"{l.name,-16} {data.Length / (float)RadioVoiceSynth.SampleRate,5:0.00}s / 자막 {l.sec}s  peak {peak:0.00} rms {rms:0.000}  합성 {sw.Elapsed.TotalMilliseconds:0.0}ms");
        }
    }

    static void WriteWav(string path, float[] data, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = data.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var x in data) w.Write((short)Math.Clamp((int)(x * 32767f), -32768, 32767));
    }
}
