using LibnfcSharp.Mifare;
using System;
using System.IO;
using System.Linq;
using YetAnotherMifareTool.Extensions;

namespace YetAnotherMifareTool.Models
{
    internal class DumpFile : Toy
    {
        private const int DUMP_SIZE = 1024;
        private const byte ID_SIZE = 0x02;
        private const byte ID_OFFSET = 0x10;
        private const byte VARIANT_SIZE = 0x02;
        private const byte VARIANT_OFFSET = 0x1C;

        public string FilePath { get; set; }
        public bool IsValid => Data != null && Data.Length == DUMP_SIZE;

        public DumpFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Dump file path cannot be null or empty.", nameof(filePath));

            if (!File.Exists(filePath))
                throw new FileNotFoundException("Dump file not found.", filePath);

            FilePath = filePath;
            Data = File.ReadAllBytes(FilePath);
            Name = Path.GetFileName(FilePath);

            if (Data.Length < DUMP_SIZE)
                throw new InvalidDataException($"Invalid dump size ({Data.Length} bytes); expected {DUMP_SIZE} bytes.");

            ManufacturerBlock = Data.Take(MifareClassic.BLOCK_SIZE).ToArray();
            Id = Data.Skip(ID_OFFSET).Take(ID_SIZE).ToArray().ToUInt16();
            Variant = Data.Skip(VARIANT_OFFSET).Take(VARIANT_SIZE).ToArray().ToUInt16();
        }
    }
}
