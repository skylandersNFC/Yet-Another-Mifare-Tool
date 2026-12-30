#nullable enable
using System;
using System.IO;
using System.Linq;
using LibnfcSharp;
using LibnfcSharp.Mifare;
using LibnfcSharp.Mifare.Enums;
using LibnfcSharp.Mifare.Extensions;
using LibnfcSharp.Mifare.Models;
using YetAnotherMifareTool.Builder;
using YetAnotherMifareTool.Extensions;
using YetAnotherMifareTool.Models;
using YetAnotherMifareTool.Utils;

namespace YetAnotherMifareTool.Services
{
    // Each operation follows the matching method in the Windows MainForm.cs.
    internal sealed class YamtNfcService
    {
        internal readonly record struct LogEntry(LogLevel Level, string Message);

        private const string NoNfcTagFound = "No tag detected on the NFC reader.";
        private const string UnableToReadManufacturerBlock =
            "This is not a MIFARE S50 1K tag. Only this type works with Skylanders.";

        public DumpFile Inspect(string filePath) => new DumpFile(filePath);

        public bool IdentifyTag(IProgress<LogEntry> log) =>
            WithTag(log, mifare =>
            {
                ReadTagInfo(mifare, log);
                return true;
            });

        public bool DumpTag(string outputDirectory, IProgress<LogEntry> log) =>
            WithTag(log, mifare =>
            {
                ReadTagInfo(mifare, log);

                if (!mifare.ReadCard(out var cardData))
                    return false;

                cardData = cardData.UnlockAccessConditions();
                Directory.CreateDirectory(outputDirectory);
                string filePath = Path.Combine(outputDirectory,
                    $"{Convert.ToHexString(mifare.Uid)}_{DateTime.Now:yyyyMMdd_HHmmss}.dump");

                File.WriteAllBytes(filePath, cardData);
                Info(log, "Dump saved to " + filePath);
                return true;
            });

        public bool WriteDump(string dumpPath, IProgress<LogEntry> log)
        {
            var dump = new DumpFile(dumpPath);
            if (!dump.IsValid)
                throw new InvalidOperationException("Dump file is not a valid 1024-byte image.");

            return WithTag(log, mifare =>
            {
                var (info, sector0Unlocked) = ReadTagInfo(mifare, log);
                bool sameManufacturer = info.RawData.SequenceEqual(dump.ManufacturerBlock);

                Toy FromDump() => new ToyBuilder()
                    .WithRecalculatedKeys()
                    .WithUnlockedAccessConditions()
                    .BuildFromDumpFile(dump);

                Toy FromScratch() => new ToyBuilder()
                    .WithManufacturerBlock(info.RawData)
                    .WithId(dump.Id)
                    .WithVariant(dump.Variant)
                    .WithRecalculatedKeys()
                    .WithUnlockedAccessConditions()
                    .BuildFromScratch();

                Toy toy;
                switch (mifare.MagicCardType)
                {
                    case MifareMagicCardType.GEN_1:
                        if (sector0Unlocked)
                        {
                            if (sameManufacturer)
                                toy = FromDump();
                            else if (dump.HasSignature)
                                throw new InvalidOperationException(
                                    "Error: Unable to write an Imaginator to a Gen1 UID locked tag. Use an older Skylander or a Gen1A UID unlocked tag.");
                            else
                                toy = FromScratch();
                        }
                        else
                        {
                            if (!sameManufacturer)
                                throw new InvalidOperationException(
                                    "Error: UID locked and Sector 0 locked (by access conditions). Use another NFC tag.");
                            toy = FromDump();
                        }
                        break;

                    case MifareMagicCardType.GEN_1A:
                    case MifareMagicCardType.GEN_1B:
                        toy = FromDump();
                        break;

                    case MifareMagicCardType.GEN_2:
                        if (!sector0Unlocked)
                            throw new InvalidOperationException(
                                "Error: Sector 0 locked (by access conditions). Use another NFC tag.");

                        if (sameManufacturer || mifare.HasUnlockedAccessConditions(1, out _))
                            toy = FromDump();
                        else if (!dump.HasSignature)
                            toy = FromScratch();
                        else
                            throw new InvalidOperationException(
                                "Error: Unable to write an Imaginator to a previously used Gen2 CUID tag. Please use an older Skylander or another unused Gen2 tag.");
                        break;

                    default:
                        throw new InvalidOperationException("Error: Unknown NFC tag type. Use another one.");
                }

                return mifare.WriteDump(toy.Data);
            });
        }

        public bool ResetTag(IProgress<LogEntry> log) =>
            WithTag(log, mifare =>
            {
                ReadTagInfo(mifare, log);
                return mifare.ResetCard(MagicExtension.RESET_BLOCK_IDXS, MifareClassic.EMPTY_BLOCK);
            });

        public bool FormatTag(IProgress<LogEntry> log) =>
            WithTag(log, mifare =>
            {
                if (!mifare.SetUid(null, format: true))
                    throw new InvalidOperationException(
                        $"Error: Failed to factory format the NFC tag. This feature only works for {MifareMagicCardType.GEN_1A.ToDescription()} & {MifareMagicCardType.GEN_1B.ToDescription()} tags!");

                Info(log, "NFC tag factory formatted.");
                return true;
            });

        private static bool WithTag(IProgress<LogEntry> log, Func<MifareClassic, bool> work)
        {
            using var context = new NfcContext();
            using var device = context.OpenDevice();
            var mifare = new MifareClassic(device);

            mifare.RegisterLogCallback((level, message) => log.Report(new LogEntry(level, message)));
            mifare.InitialDevice();

            if (!mifare.SelectCard())
                throw new InvalidOperationException(NoNfcTagFound);

            return work(mifare);
        }

        private static (ManufacturerInfo Info, bool Sector0Unlocked) ReadTagInfo(
            MifareClassic mifare, IProgress<LogEntry> log)
        {
            mifare.RegisterKeyAProviderCallback(Crypto.CalculateKeyA);
            mifare.IdentifyMagicCardType();

            if (!mifare.ReadManufacturerInfo(out var info))
                throw new InvalidOperationException(UnableToReadManufacturerBlock);

            bool unlocked = mifare.HasUnlockedAccessConditions(0, out var ac0);
            string nl = Environment.NewLine;
            Info(log,
                $"{nl}{nl}" +
                $"UID: {Convert.ToHexString(mifare.Uid)}{nl}" +
                $"BCC: {info.Bcc:X2}{nl}" +
                $"SAK: {mifare.Sak:X2} ({info.Sak:X2}){nl}" +
                $"ATQA: {Convert.ToHexString(mifare.Atqa)} ({Convert.ToHexString(info.Atqa)}){nl}" +
                $"Type: {mifare.MagicCardType.ToDescription()}{nl}" +
                $"AC Sector 0: {Convert.ToHexString(ac0)} ({(unlocked ? "Unlocked" : "Locked")}){nl}");

            return (info, unlocked);
        }

        private static void Info(IProgress<LogEntry> log, string message) =>
            log.Report(new LogEntry(LogLevel.Information, message));
    }
}
