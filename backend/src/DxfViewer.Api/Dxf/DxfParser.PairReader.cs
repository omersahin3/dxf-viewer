using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>Grup kodu/değer çiftlerini sırayla okur; geçerli çift <see cref="Code"/> ve <see cref="Value"/>'dedir.</summary>
    private sealed class PairReader : IDisposable
    {
        private readonly StreamReader _reader;
        private long _lineNo;

        public void Dispose() => _reader.Dispose();

        public PairReader(Stream stream)
        {
            var start = new byte[22];
            var loaded = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            if (loaded >= 18 && Encoding.ASCII.GetString(start, 0, 18) == "AutoCAD Binary DXF")
            {
                throw new DxfException(
                    "İkili (binary) DXF desteklenmiyor; dosyayı ASCII DXF olarak kaydedin.",
                    "Binary DXF is not supported; save the file as ASCII DXF."
                );
            }

            var bom = loaded >= 3 && start[0] == 0xEF && start[1] == 0xBB && start[2] == 0xBF;
            stream.Seek(bom ? 3 : 0, SeekOrigin.Begin);
            // Satırlar bayt bayt (Latin-1) okunur: kod sayfası ancak HEADER okununca bilinir. Sayılar ve grup kodları
            // ASCII'dir; metinler ve katman adları sonradan Durum.Coz ile çözülür.
            _reader = new StreamReader(
                stream,
                Encoding.Latin1,
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 1 << 16,
                leaveOpen: true
            );
        }

        public int Code { get; private set; }
        public string Value { get; private set; } = "";

        /// <summary>Değer satırının kırpılmamış hâli: baştaki ve sondaki boşluklar anlamlı olabilir (parçalara bölünmüş SAT metni).</summary>
        public string RawValue { get; private set; } = "";

        public bool AtEnd { get; private set; }

        public bool Advance()
        {
            if (AtEnd)
            {
                return false;
            }

            var codeLine = _reader.ReadLine();
            if (codeLine is null)
            {
                AtEnd = true;
                return false;
            }
            _lineNo++;
            var valueLine = _reader.ReadLine();
            _lineNo++;
            if (valueLine is null)
            {
                if (string.IsNullOrWhiteSpace(codeLine))
                {
                    AtEnd = true;
                    return false;
                }
                throw new DxfException(
                    $"Satır {_lineNo - 1}: grup kodunun değeri eksik.",
                    $"Line {_lineNo - 1}: the group code has no value."
                );
            }
            if (
                !int.TryParse(
                    codeLine.AsSpan().Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var code
                )
            )
            {
                throw new DxfException(
                    $"Satır {_lineNo - 1}: geçersiz grup kodu '{codeLine.Trim()}'. Dosya geçerli bir ASCII DXF değil.",
                    $"Line {_lineNo - 1}: invalid group code '{codeLine.Trim()}'. The file is not a valid ASCII DXF."
                );
            }

            Code = code;
            RawValue = valueLine;
            Value = valueLine.Trim();
            return true;
        }

        public bool AtSectionEnd => Code == 0 && Value == "ENDSEC";

        /// <summary>Geçerli kayıttan (kod 0) sonraki alanları bir sonraki kod 0'a kadar <paramref name="fields"/>'a okur.</summary>
        public void ReadFields(List<(int Code, string Value)> fields)
        {
            fields.Clear();
            while (Advance() && Code != 0)
            {
                fields.Add((Code, Value));
            }
        }

        /// <summary>
        /// <see cref="ReadFields(List{ValueTuple{int, string}})"/> gibi; ayrıca metin alanlarının (1, 3) kırpılmamış değerlerini
        /// <paramref name="rawText"/>'e yazar (2013 öncesi bölge ve katıların SAT metni parça sınırındaki boşluğu korumalı).
        /// </summary>
        public void ReadFields(List<(int Code, string Value)> fields, List<(int Code, string Value)> rawText)
        {
            fields.Clear();
            rawText.Clear();
            while (Advance() && Code != 0)
            {
                fields.Add((Code, Value));
                if (Code is 1 or 3)
                {
                    rawText.Add((Code, RawValue));
                }
            }
        }
    }
}
