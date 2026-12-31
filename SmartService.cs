using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PRONTO
{
    public enum Saude { Bom = 0, Atencao = 1, Ruim = 2 }

    public sealed class AtributoSmart
    {
        public byte Id { get; init; }
        public string Nome { get; init; } = "";
        public byte Atual { get; init; }
        public byte Pior { get; init; }
        public byte Limite { get; init; }
        public byte[] RawBytes { get; init; } = new byte[6];
        public ulong Raw { get; init; }
        public Saude Estado { get; set; }

        public string IdHex => Id.ToString("X2");

        public string CorEstadoHex => Estado switch
        {
            Saude.Ruim => "#EF4444",
            Saude.Atencao => "#F59E0B",
            _ => "#38BDF8"
        };

        public string RawHex
        {
            get
            {
                var sb = new StringBuilder();
                for (int i = 5; i >= 0; i--) sb.Append(RawBytes[i].ToString("X2"));
                return sb.ToString();
            }
        }
    }

    public sealed class DiscoInfo
    {
        public int Numero { get; set; }
        public string Modelo { get; set; } = "";
        public string Firmware { get; set; } = "";
        public string Serial { get; set; } = "";
        public string Interface { get; set; } = "";
        public string ModoTransferencia { get; set; } = "";
        public string Padrao { get; set; } = "";
        public string Recursos { get; set; } = "";
        public string TipoMidia { get; set; } = "";
        public double CapacidadeGB { get; set; }
        public int BufferKB { get; set; }
        public List<AtributoSmart> Atributos { get; } = new();
        public Saude Saude { get; set; } = Saude.Bom;
        public int? Temperatura { get; set; }
        public ulong? HorasLigado { get; set; }
        public ulong? CiclosLigado { get; set; }
        public string? Erro { get; set; }
        public string Via { get; set; } = "";

        public byte[]? IdentifyBruto { get; set; }
        public byte[]? AtributosBruto { get; set; }
        public byte[]? LimitesBruto { get; set; }

        public override string ToString()
        {
            if (string.IsNullOrWhiteSpace(Modelo))
                return $"PhysicalDrive{Numero} (Sem resposta ATA/SAT)";
            return $"Disco {Numero} — {Modelo} ({CapacidadeGB:F1} GB)";
        }
    }

    public static class SmartService
    {
        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1;
        const uint FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;

        const uint SMART_SEND_DRIVE_COMMAND = 0x0007C084;
        const uint SMART_RCV_DRIVE_DATA = 0x0007C088;

        const byte ATA_IDENTIFY = 0xEC;
        const byte ATA_SMART = 0xB0;
        const byte SMART_READ_DATA = 0xD0;
        const byte SMART_READ_THRESHOLDS = 0xD1;
        const byte SMART_ENABLE = 0xD8;
        const byte SMART_CYL_LOW = 0x4F;
        const byte SMART_CYL_HIGH = 0xC2;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string nome, uint acesso, uint compartilhar, IntPtr seguranca,
            uint disposicao, uint flags, IntPtr modelo);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint codigo, byte[] entrada, uint tamEntrada,
            byte[] saida, uint tamSaida, out uint retornados, IntPtr overlapped);

        public static List<DiscoInfo> LerTodos()
        {
            var lista = new List<DiscoInfo>();
            for (int i = 0; i < 32; i++)
            {
                using var h = CreateFile($@"\\.\PhysicalDrive{i}", GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (h.IsInvalid) continue;
                lista.Add(Ler(h, i));
            }
            return lista;
        }

        static DiscoInfo Ler(SafeFileHandle h, int numero)
        {
            var d = new DiscoInfo { Numero = numero };

            bool sat = false;
            var id = Ata(h, false, 0, 1, 0, 0, ATA_IDENTIFY, 512, out string erroId);
            if (id == null)
            {
                id = Ata(h, true, 0, 1, 0, 0, ATA_IDENTIFY, 512, out string erroSat);
                if (id == null)
                {
                    d.Erro = $"IDENTIFY não respondeu (nativo: {erroId}; SAT: {erroSat}). Pode ser NVMe, ponte USB sem suporte a SAT ou controladora RAID.";
                    return d;
                }
                sat = true;
            }
            d.Via = sat ? "SAT pass-through (ponte USB)" : "IOCTL nativo (SMART_RCV_DRIVE_DATA)";

            Ata(h, sat, SMART_ENABLE, 0, SMART_CYL_LOW, SMART_CYL_HIGH, ATA_SMART, 0, out _);

            d.IdentifyBruto = id;
            ParseIdentify(d, id);

            var attr = Ata(h, sat, SMART_READ_DATA, 1, SMART_CYL_LOW, SMART_CYL_HIGH, ATA_SMART, 512, out string erroAttr);
            var thr = Ata(h, sat, SMART_READ_THRESHOLDS, 1, SMART_CYL_LOW, SMART_CYL_HIGH, ATA_SMART, 512, out _);
            if (attr == null)
            {
                d.Erro = $"Atributos S.M.A.R.T. não disponíveis ({erroAttr}).";
                return d;
            }
            d.AtributosBruto = attr;
            d.LimitesBruto = thr;
            ParseAtributos(d, attr, thr);
            return d;
        }

        static byte[]? Ata(SafeFileHandle h, bool sat, byte feature, byte count, byte cylLow, byte cylHigh,
            byte command, int tamDados, out string erro)
        {
            if (sat) return AtaSat(h, feature, count, cylLow, cylHigh, command, tamDados, out erro);

            uint ioctl = tamDados == 0 ? SMART_SEND_DRIVE_COMMAND : SMART_RCV_DRIVE_DATA;
            var entrada = new byte[32];
            entrada[4] = feature;
            entrada[5] = count;
            entrada[6] = 1;
            entrada[7] = cylLow;
            entrada[8] = cylHigh;
            entrada[9] = 0xA0;
            entrada[10] = command;

            var saida = new byte[16 + tamDados];
            if (!DeviceIoControl(h, ioctl, entrada, (uint)entrada.Length, saida, (uint)saida.Length, out _, IntPtr.Zero))
            {
                erro = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return null;
            }
            if (saida[4] != 0)
            {
                erro = $"erro do driver {saida[4]}, erro IDE {saida[5]}";
                return null;
            }
            erro = "";
            var dados = new byte[tamDados];
            Array.Copy(saida, 16, dados, 0, tamDados);
            return dados;
        }

        const uint IOCTL_SCSI_PASS_THROUGH = 0x0004D004;

        [StructLayout(LayoutKind.Sequential)]
        struct ScsiPassThrough
        {
            public ushort Length;
            public byte ScsiStatus;
            public byte PathId;
            public byte TargetId;
            public byte Lun;
            public byte CdbLength;
            public byte SenseInfoLength;
            public byte DataIn;
            public uint DataTransferLength;
            public uint TimeOutValue;
            public IntPtr DataBufferOffset;
            public uint SenseInfoOffset;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Cdb;
        }

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "DeviceIoControl")]
        static extern bool DeviceIoControlPtr(SafeFileHandle h, uint codigo, IntPtr entrada, uint tamEntrada,
            IntPtr saida, uint tamSaida, out uint retornados, IntPtr overlapped);

        static byte[]? AtaSat(SafeFileHandle h, byte feature, byte count, byte cylLow, byte cylHigh,
            byte command, int tamDados, out string erro)
        {
            erro = "";
            foreach (byte dispositivo in new byte[] { 0x00, 0xA0 })
            {
                var r = SatUmaVez(h, feature, count, cylLow, cylHigh, dispositivo, command, tamDados, out erro);
                if (r != null) return r;
            }
            return null;
        }

        static byte[]? SatUmaVez(SafeFileHandle h, byte feature, byte count, byte cylLow, byte cylHigh,
            byte dispositivo, byte command, int tamDados, out string erro)
        {
            int cab = Marshal.SizeOf<ScsiPassThrough>();
            int offSense = cab;
            int offDados = (cab + 32 + 7) & ~7;
            int total = offDados + Math.Max(tamDados, 1);
            bool semDados = tamDados == 0;

            IntPtr buf = Marshal.AllocHGlobal(total);
            try
            {
                for (int i = 0; i < total; i++) Marshal.WriteByte(buf, i, 0);

                var cdb = new byte[16];
                cdb[0] = 0xA1;
                cdb[1] = semDados ? (byte)(3 << 1) : (byte)(4 << 1);
                cdb[2] = semDados ? (byte)0x00 : (byte)0x0E;
                cdb[3] = feature;
                cdb[4] = count;
                cdb[5] = command == ATA_SMART ? (byte)1 : (byte)0;
                cdb[6] = cylLow;
                cdb[7] = cylHigh;
                cdb[8] = dispositivo;
                cdb[9] = command;

                var s = new ScsiPassThrough
                {
                    Length = (ushort)cab,
                    CdbLength = 12,
                    SenseInfoLength = 32,
                    DataIn = (byte)(semDados ? 2 : 1),
                    DataTransferLength = (uint)tamDados,
                    TimeOutValue = 10,
                    DataBufferOffset = (IntPtr)offDados,
                    SenseInfoOffset = (uint)offSense,
                    Cdb = cdb
                };
                Marshal.StructureToPtr(s, buf, false);

                if (!DeviceIoControlPtr(h, IOCTL_SCSI_PASS_THROUGH, buf, (uint)total, buf, (uint)total, out _, IntPtr.Zero))
                {
                    erro = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return null;
                }

                byte status = Marshal.ReadByte(buf, 2);
                if (status != 0)
                {
                    byte senseKey = (byte)(Marshal.ReadByte(buf, offSense + 2) & 0x0F);
                    erro = $"status SCSI {status}, sense key {senseKey}";
                    return null;
                }

                erro = "";
                var dados = new byte[tamDados];
                if (tamDados > 0) Marshal.Copy(IntPtr.Add(buf, offDados), dados, 0, tamDados);
                return dados;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        static ushort Palavra(byte[] b, int w) => (ushort)(b[w * 2] | (b[w * 2 + 1] << 8));

        static string TextoAta(byte[] b, int primeiraPalavra, int qtdPalavras)
        {
            var chars = new char[qtdPalavras * 2];
            for (int i = 0; i < qtdPalavras; i++)
            {
                ushort w = Palavra(b, primeiraPalavra + i);
                chars[i * 2] = (char)(w >> 8);
                chars[i * 2 + 1] = (char)(w & 0xFF);
            }
            return new string(chars).Trim('\0', ' ');
        }

        static void ParseIdentify(DiscoInfo d, byte[] b)
        {
            d.Serial = TextoAta(b, 10, 10);
            d.Firmware = TextoAta(b, 23, 4);
            d.Modelo = TextoAta(b, 27, 20);
            d.BufferKB = Palavra(b, 21) / 2;

            bool lba48 = (Palavra(b, 83) & (1 << 10)) != 0;
            ulong setores = lba48
                ? (ulong)Palavra(b, 100) | ((ulong)Palavra(b, 101) << 16) | ((ulong)Palavra(b, 102) << 32) | ((ulong)Palavra(b, 103) << 48)
                : (ulong)Palavra(b, 60) | ((ulong)Palavra(b, 61) << 16);
            d.CapacidadeGB = setores * 512.0 / 1_000_000_000.0;

            ushort w76 = Palavra(b, 76);
            bool sata = w76 != 0 && w76 != 0xFFFF;
            d.Interface = sata ? "Serial ATA" : "Parallel ATA";

            if (sata)
            {
                string Velocidade(ushort bits)
                {
                    if ((bits & 0x08) != 0) return "SATA/600";
                    if ((bits & 0x04) != 0) return "SATA/300";
                    if ((bits & 0x02) != 0) return "SATA/150";
                    return "----";
                }
                d.ModoTransferencia = $"{Velocidade(Palavra(b, 77))} | {Velocidade(w76)}";
            }
            else
            {
                ushort w88 = Palavra(b, 88);
                string[] udma = { "UDMA/16", "UDMA/25", "UDMA/33", "UDMA/44", "UDMA/66", "UDMA/100", "UDMA/133" };
                int ativo = -1, maximo = -1;
                for (int i = 0; i < 7; i++)
                {
                    if ((w88 & (1 << i)) != 0) maximo = i;
                    if ((w88 & (1 << (i + 8))) != 0) ativo = i;
                }
                d.ModoTransferencia = $"{(ativo >= 0 ? udma[ativo] : "----")} | {(maximo >= 0 ? udma[maximo] : "----")}";
            }

            ushort w80 = Palavra(b, 80);
            int versao = -1;
            for (int i = 14; i >= 1; i--) if ((w80 & (1 << i)) != 0) { versao = i; break; }
            d.Padrao = versao switch
            {
                >= 4 and <= 7 => $"ATA/ATAPI-{versao}",
                8 => "ATA8-ACS",
                9 => "ACS-2",
                10 => "ACS-3",
                11 => "ACS-4",
                3 => "ATA-3",
                _ => "----"
            };

            var rec = new List<string>();
            if ((Palavra(b, 82) & 1) != 0) rec.Add("S.M.A.R.T.");
            if ((Palavra(b, 83) & (1 << 3)) != 0) rec.Add("APM");
            if ((Palavra(b, 83) & (1 << 9)) != 0) rec.Add("AAM");
            if (lba48) rec.Add("48bit LBA");
            if (sata && (w76 & (1 << 8)) != 0) rec.Add("NCQ");
            if ((Palavra(b, 169) & 1) != 0) rec.Add("TRIM");
            d.Recursos = string.Join(", ", rec);

            ushort rpm = Palavra(b, 217);
            d.TipoMidia = rpm == 1 ? "SSD" : (rpm > 1 && rpm < 0xFFFF) ? $"HDD {rpm} RPM" : "Não informado";
        }

        static void ParseAtributos(DiscoInfo d, byte[] attr, byte[]? thr)
        {
            for (int i = 0; i < 30; i++)
            {
                int off = 2 + i * 12;
                byte id = attr[off];
                if (id == 0) continue;

                var raw = new byte[6];
                Array.Copy(attr, off + 5, raw, 0, 6);
                ulong valor = 0;
                for (int k = 5; k >= 0; k--) valor = (valor << 8) | raw[k];

                byte limite = 0;
                if (thr != null)
                {
                    for (int j = 0; j < 30; j++)
                    {
                        int o2 = 2 + j * 12;
                        if (thr[o2] == id) { limite = thr[o2 + 1]; break; }
                    }
                }

                var a = new AtributoSmart
                {
                    Id = id,
                    Nome = NomeAtributo(id),
                    Atual = attr[off + 3],
                    Pior = attr[off + 4],
                    Limite = limite,
                    RawBytes = raw,
                    Raw = valor
                };
                a.Estado = EstadoAtributo(a);
                d.Atributos.Add(a);
            }

            d.Saude = d.Atributos.Count == 0 ? Saude.Bom : d.Atributos.Max(x => x.Estado);

            var temp = d.Atributos.FirstOrDefault(x => x.Id == 0xC2) ?? d.Atributos.FirstOrDefault(x => x.Id == 0xBE);
            if (temp != null) d.Temperatura = temp.RawBytes[0];
            d.HorasLigado = d.Atributos.FirstOrDefault(x => x.Id == 0x09)?.Raw & 0xFFFFFFFF;
            d.CiclosLigado = d.Atributos.FirstOrDefault(x => x.Id == 0x0C)?.Raw & 0xFFFFFFFF;
        }

        static Saude EstadoAtributo(AtributoSmart a)
        {
            if (a.Limite > 0 && a.Limite < 0xFE && a.Atual <= a.Limite) return Saude.Ruim;
            if ((a.Id == 0x05 || a.Id == 0xC5 || a.Id == 0xC6) && (a.Raw & 0xFFFF) > 0) return Saude.Atencao;
            return Saude.Bom;
        }

        static string NomeAtributo(byte id) => id switch
        {
            0x01 => "Read Error Rate",
            0x02 => "Throughput Performance",
            0x03 => "Spin-Up Time",
            0x04 => "Start/Stop Count",
            0x05 => "Reallocated Sectors Count",
            0x07 => "Seek Error Rate",
            0x08 => "Seek Time Performance",
            0x09 => "Power-On Hours",
            0x0A => "Spin Retry Count",
            0x0B => "Recalibration Retries",
            0x0C => "Power Cycle Count",
            0xAA => "Available Reserved Space",
            0xAB => "Program Fail Count",
            0xAC => "Erase Fail Count",
            0xAD => "Wear Leveling Count",
            0xB7 => "SATA Downshift Error Count",
            0xB8 => "End-to-End Error",
            0xBB => "Reported Uncorrectable Errors",
            0xBC => "Command Timeout",
            0xBD => "High Fly Writes",
            0xBE => "Airflow Temperature",
            0xBF => "G-Sense Error Rate",
            0xC0 => "Power-off Retract Count",
            0xC1 => "Load/Unload Cycle Count",
            0xC2 => "Temperature",
            0xC3 => "Hardware ECC Recovered",
            0xC4 => "Reallocation Event Count",
            0xC5 => "Current Pending Sector Count",
            0xC6 => "Uncorrectable Sector Count",
            0xC7 => "UltraDMA CRC Error Count",
            0xC8 => "Write Error Rate",
            0xE7 => "SSD Life Left",
            0xE8 => "Endurance Remaining",
            0xE9 => "Media Wearout Indicator",
            0xF1 => "Total Host Writes",
            0xF2 => "Total Host Reads",
            _ => $"Atributo desconhecido ({id:X2})"
        };
    }
}