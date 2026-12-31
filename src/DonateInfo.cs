using System;
using System.IO;
using System.Text;

// Single source of truth for Support / Donation payment details and offline NAPAS 247 VietQR payload.
static class DonateInfo
{
    public struct FieldRow
    {
        public string Label;
        public string Value;
        public bool Monospace;
        public bool MultiLine;
        public bool Accent;
    }

    public const string BankBin = "970415"; // VietinBank (NAPAS BIN)
    public const string AccountNumber = "106875866606";
    public const string AccountHolder = "NGUYEN DUC QUI";
    public const string SwiftCode = "ICBVVNVX";

    public static readonly FieldRow[] WiseRows =
    {
        new FieldRow { Label = "Currency", Value = "VND (Vietnamese Dong)" },
        new FieldRow { Label = "Account Holder Name", Value = AccountHolder },
        new FieldRow { Label = "Bank Name", Value = "VietinBank" },
        new FieldRow { Label = "Account Number", Value = AccountNumber, Monospace = true, Accent = true },
        new FieldRow { Label = "City / Country (if required)", Value = "Tay Ninh, Vietnam" }
    };

    public static readonly FieldRow[] SwiftRows =
    {
        new FieldRow { Label = "Beneficiary Name", Value = AccountHolder },
        new FieldRow { Label = "Beneficiary Address", Value = "Duc Hoa, Tay Ninh, Vietnam" },
        new FieldRow { Label = "Account Number", Value = AccountNumber, Monospace = true },
        new FieldRow { Label = "Bank Name", Value = "Vietnam Joint Stock Commercial Bank for Industry and Trade (VietinBank)", MultiLine = true },
        new FieldRow { Label = "Branch", Value = "Duc Hoa Branch" },
        new FieldRow { Label = "SWIFT / BIC Code", Value = SwiftCode, Monospace = true, Accent = true },
        new FieldRow { Label = "Bank Address", Value = "108 Tran Hung Dao Street, Hoan Kiem District, Hanoi, Vietnam", MultiLine = true }
    };

    public static readonly string VietQrPayload = BuildStaticVietQr(BankBin, AccountNumber);

    public static string FormatWiseBlock()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Donate via Wise / Remitly (Vietnam Bank Transfer)");
        for (int i = 0; i < WiseRows.Length; i++)
            sb.Append(WiseRows[i].Label).Append(": ").AppendLine(WiseRows[i].Value);
        return sb.ToString().TrimEnd();
    }

    public static string FormatSwiftBlock()
    {
        var sb = new StringBuilder();
        sb.AppendLine("SWIFT International Wire Transfer");
        for (int i = 0; i < SwiftRows.Length; i++)
            sb.Append(SwiftRows[i].Label).Append(": ").AppendLine(SwiftRows[i].Value);
        return sb.ToString().TrimEnd();
    }

    static string Tlv(string tag, string value)
    {
        return tag + value.Length.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + value;
    }

    // EMVCo / NAPAS 247 CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF, no reflection, no final XOR)
    public static ushort Crc16CcittFalse(byte[] bytes)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < bytes.Length; i++)
        {
            crc ^= (ushort)(bytes[i] << 8);
            for (int b = 0; b < 8; b++)
            {
                if ((crc & 0x8000) != 0) crc = (ushort)((crc << 1) ^ 0x1021);
                else crc <<= 1;
            }
        }
        return crc;
    }

    public static string BuildStaticVietQr(string bankBin, string accountNo)
    {
        string beneficiary = Tlv("00", bankBin) + Tlv("01", accountNo);
        string napas38 = Tlv("00", "A000000727") + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");
        string body = Tlv("00", "01") + Tlv("01", "11") + Tlv("38", napas38) + Tlv("53", "704") + Tlv("58", "VN") + "6304";
        ushort crc = Crc16CcittFalse(Encoding.ASCII.GetBytes(body));
        return body + crc.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static void RunSelfTest()
    {
        ushort tv = Crc16CcittFalse(Encoding.ASCII.GetBytes("123456789"));
        if (tv != 0x29B1)
            throw new InvalidDataException("CRC16-CCITT-FALSE self-test failed: expected 0x29B1, got 0x" + tv.ToString("X4"));
        const string expectedPayload = "00020101021138560010A0000007270126000697041501121068758666060208QRIBFTTA53037045802VN63045BF4";
        if (!string.Equals(VietQrPayload, expectedPayload, StringComparison.Ordinal))
            throw new InvalidDataException("VietQR payload mismatch: " + VietQrPayload);
#if !PETCORE // Core Image draws the code on macOS
        bool[,] mod = QrCodeEncoder.EncodeText(VietQrPayload);
        if (mod.GetLength(0) != 41)
            throw new InvalidDataException("Unexpected VietQR module grid size: " + mod.GetLength(0));
#endif
    }
}
