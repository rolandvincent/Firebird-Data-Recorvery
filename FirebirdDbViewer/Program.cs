using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using FirebirdSql.Data.FirebirdClient;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "/?")
        {
            PrintUsage();
            return args.Length == 0 ? 1 : 0;
        }

        try
        {
            RecoveryOptions options = RecoveryOptions.Parse(args);
            if (options.DirectExport)
            {
                DirectDatabaseExporter exporter = new(options);
                exporter.Export(args[0]);
            }
            else
            {
                FirebirdForensicParser parser = new(options);
                parser.ScanDatabase(args[0]);
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Gagal: {ex.Message}");
            return 2;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("FirebirdDbViewer - pembaca forensik file Firebird rusak");
        Console.WriteLine();
        Console.WriteLine("Pemakaian:");
        Console.WriteLine("  FirebirdDbViewer <file.fdb> [folder-output] [--direct-export] [--include-unknown-rows] [--page-size N] [--min-string N] [--all-pages] [--metadata-csv file] [--schema-db file] [--schema-isql file] [--relation-map-csv file] [--no-schema-sibling]");
        Console.WriteLine();
        Console.WriteLine("Contoh:");
        Console.WriteLine("  FirebirdDbViewer D:\\data\\rusak.fdb D:\\recovery --min-string 5");
        Console.WriteLine("  FirebirdDbViewer D:\\data\\rusak.fdb D:\\recovery --metadata-csv D:\\schema\\metadata.csv");
        Console.WriteLine("  FirebirdDbViewer D:\\data\\rusak.fdb D:\\recovery --schema-db D:\\FDB\\data_old.gdb --schema-isql \"C:\\Program Files (x86)\\Firebird\\Firebird_2_5\\bin\\isql.exe\"");
        Console.WriteLine("  FirebirdDbViewer D:\\FDB\\data_old.gdb D:\\export --direct-export --schema-client D:\\FDB\\fbclient.dll");
        Console.WriteLine();
        Console.WriteLine("Catatan: tool ini tidak menjalankan SQL. Tool membaca byte/page yang masih utuh");
        Console.WriteLine("dan mengekstrak teks yang masih bisa dipulihkan dari database corrupt.");
        Console.WriteLine("Jika metadata tidak diberikan, tool akan mencoba database target, sibling data_old.gdb, lalu raw page.");
        Console.WriteLine("Format metadata.csv: relation_id,table_name,column_name,ordinal_position");
        Console.WriteLine("Format relation-map.csv: corrupt_relation_id,table_name");
        Console.WriteLine("Page size umum Firebird lama: 1024, 2048, 4096, 8192, 16384.");
    }
}

public sealed class RecoveryOptions
{
    public string OutputDirectory { get; private init; } = "";
    public string? MetadataCsvPath { get; private init; }
    public string? SchemaDatabasePath { get; private init; }
    public string SchemaUser { get; private init; } = "SYSDBA";
    public string SchemaPassword { get; private init; } = "masterkey";
    public string? SchemaClientLibrary { get; private init; }
    public string? SchemaIsqlPath { get; private init; }
    public string? RelationMapCsvPath { get; private init; }
    public int? ForcedPageSize { get; private init; }
    public int MinimumStringLength { get; private init; } = 4;
    public bool ScanAllPagesForStrings { get; private init; }
    public bool DirectExport { get; private init; }
    public bool IncludeUnknownRows { get; private init; }
    public bool NoSchemaSibling { get; private init; }

    public RecoveryOptions WithSchemaDatabasePath(string schemaDatabasePath)
    {
        return new RecoveryOptions
        {
            OutputDirectory = OutputDirectory,
            MetadataCsvPath = MetadataCsvPath,
            SchemaDatabasePath = schemaDatabasePath,
            SchemaUser = SchemaUser,
            SchemaPassword = SchemaPassword,
            SchemaClientLibrary = SchemaClientLibrary,
            SchemaIsqlPath = SchemaIsqlPath,
            RelationMapCsvPath = RelationMapCsvPath,
            ForcedPageSize = ForcedPageSize,
            MinimumStringLength = MinimumStringLength,
            ScanAllPagesForStrings = ScanAllPagesForStrings,
            DirectExport = DirectExport,
            IncludeUnknownRows = IncludeUnknownRows,
            NoSchemaSibling = NoSchemaSibling
        };
    }

    public static RecoveryOptions Parse(string[] args)
    {
        string? outputDirectory = null;
        string? metadataCsvPath = null;
        string? schemaDatabasePath = null;
        string schemaUser = "SYSDBA";
        string schemaPassword = "masterkey";
        string? schemaClientLibrary = null;
        string? schemaIsqlPath = null;
        string? relationMapCsvPath = null;
        int? forcedPageSize = null;
        int minimumStringLength = 4;
        bool scanAllPagesForStrings = false;
        bool directExport = false;
        bool includeUnknownRows = false;
        bool noSchemaSibling = false;

        for (int i = 1; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg.Equals("--page-size", StringComparison.OrdinalIgnoreCase))
            {
                forcedPageSize = ReadPositiveInt(args, ref i, "--page-size");
            }
            else if (arg.Equals("--min-string", StringComparison.OrdinalIgnoreCase))
            {
                minimumStringLength = ReadPositiveInt(args, ref i, "--min-string");
            }
            else if (arg.Equals("--metadata-csv", StringComparison.OrdinalIgnoreCase))
            {
                metadataCsvPath = ReadRequiredValue(args, ref i, "--metadata-csv");
            }
            else if (arg.Equals("--schema-db", StringComparison.OrdinalIgnoreCase))
            {
                schemaDatabasePath = ReadRequiredValue(args, ref i, "--schema-db");
            }
            else if (arg.Equals("--schema-user", StringComparison.OrdinalIgnoreCase))
            {
                schemaUser = ReadRequiredValue(args, ref i, "--schema-user");
            }
            else if (arg.Equals("--schema-password", StringComparison.OrdinalIgnoreCase))
            {
                schemaPassword = ReadRequiredValue(args, ref i, "--schema-password");
            }
            else if (arg.Equals("--schema-client", StringComparison.OrdinalIgnoreCase))
            {
                schemaClientLibrary = ReadRequiredValue(args, ref i, "--schema-client");
            }
            else if (arg.Equals("--schema-isql", StringComparison.OrdinalIgnoreCase))
            {
                schemaIsqlPath = ReadRequiredValue(args, ref i, "--schema-isql");
            }
            else if (arg.Equals("--relation-map-csv", StringComparison.OrdinalIgnoreCase))
            {
                relationMapCsvPath = ReadRequiredValue(args, ref i, "--relation-map-csv");
            }
            else if (arg.Equals("--all-pages", StringComparison.OrdinalIgnoreCase))
            {
                scanAllPagesForStrings = true;
            }
            else if (arg.Equals("--direct-export", StringComparison.OrdinalIgnoreCase))
            {
                directExport = true;
            }
            else if (arg.Equals("--include-unknown-rows", StringComparison.OrdinalIgnoreCase))
            {
                includeUnknownRows = true;
            }
            else if (arg.Equals("--no-schema-sibling", StringComparison.OrdinalIgnoreCase))
            {
                noSchemaSibling = true;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Opsi tidak dikenal: {arg}");
            }
            else
            {
                outputDirectory ??= arg;
            }
        }

        if (minimumStringLength < 3)
        {
            throw new ArgumentException("--min-string minimal 3 agar hasil tidak terlalu berisik.");
        }

        return new RecoveryOptions
        {
            OutputDirectory = outputDirectory ?? Path.Combine(Environment.CurrentDirectory, "recovered"),
            MetadataCsvPath = metadataCsvPath,
            SchemaDatabasePath = schemaDatabasePath,
            SchemaUser = schemaUser,
            SchemaPassword = schemaPassword,
            SchemaClientLibrary = schemaClientLibrary,
            SchemaIsqlPath = schemaIsqlPath,
            RelationMapCsvPath = relationMapCsvPath,
            ForcedPageSize = forcedPageSize,
            MinimumStringLength = minimumStringLength,
            ScanAllPagesForStrings = scanAllPagesForStrings,
            DirectExport = directExport,
            IncludeUnknownRows = includeUnknownRows,
            NoSchemaSibling = noSchemaSibling
        };
    }

    private static int ReadPositiveInt(string[] args, ref int index, string optionName)
    {
        if (++index >= args.Length || !int.TryParse(args[index], out int value) || value <= 0)
        {
            throw new ArgumentException($"{optionName} membutuhkan angka positif.");
        }

        return value;
    }

    private static string ReadRequiredValue(string[] args, ref int index, string optionName)
    {
        if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]))
        {
            throw new ArgumentException($"{optionName} membutuhkan nilai.");
        }

        return args[index];
    }
}

public sealed class FirebirdForensicParser
{
    private const byte PageTypeHeader = 1;
    private const byte PageTypeData = 5;
    private static readonly int[] CommonPageSizes = [1024, 2048, 4096, 8192, 16384, 32768];

    private readonly RecoveryOptions _options;
    private SchemaMetadata? _metadata;

    public FirebirdForensicParser(RecoveryOptions options)
    {
        _options = options;
    }

    public void ScanDatabase(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("File database tidak ditemukan.", filePath);
        }

        Directory.CreateDirectory(_options.OutputDirectory);
        string tablesDirectory = Path.Combine(_options.OutputDirectory, "tables");
        Directory.CreateDirectory(tablesDirectory);

        SchemaMetadata metadata = SchemaMetadata.Load(_options, filePath);
        _metadata = metadata;
        CsvTableWriter tableWriter = new(tablesDirectory, metadata);

        string pageReportPath = Path.Combine(_options.OutputDirectory, "page_report.csv");
        string stringDumpPath = Path.Combine(_options.OutputDirectory, "recovered_strings.txt");

        using FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        int pageSize = ResolvePageSize(fs);
        long totalPages = (fs.Length + pageSize - 1) / pageSize;

        Console.WriteLine($"File          : {filePath}");
        Console.WriteLine($"Output        : {_options.OutputDirectory}");
        Console.WriteLine($"Ukuran file   : {fs.Length:N0} bytes");
        Console.WriteLine($"Page size     : {pageSize:N0} bytes");
        Console.WriteLine($"Perkiraan page: {totalPages:N0}");
        Console.WriteLine();

        int readablePages = 0;
        int dataPages = 0;
        int suspectPages = 0;
        int unreadablePages = 0;
        int recoveredStrings = 0;
        int recoveredRows = 0;
        Dictionary<int, int> relationPageCounts = [];

        using StreamWriter pageReport = new(pageReportPath, false, Encoding.UTF8);
        using StreamWriter stringDump = new(stringDumpPath, false, Encoding.UTF8);
        pageReport.WriteLine("page_number,offset,page_type,relation_id,status,string_count");

        byte[] buffer = new byte[pageSize];
        for (long pageNumber = 0; pageNumber < totalPages; pageNumber++)
        {
            long offset = pageNumber * pageSize;
            int bytesRead;

            try
            {
                bytesRead = ReadPage(fs, offset, buffer);
            }
            catch (IOException)
            {
                unreadablePages++;
                pageReport.WriteLine($"{pageNumber},{offset},,,io_error,0");
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                unreadablePages++;
                pageReport.WriteLine($"{pageNumber},{offset},,,access_error,0");
                continue;
            }

            if (bytesRead == 0)
            {
                continue;
            }

            readablePages++;
            byte pageType = buffer[0];
            bool isKnownPageType = IsKnownFirebirdPageType(pageType);
            bool shouldExtract = pageType == PageTypeData || _options.ScanAllPagesForStrings;
            if (pageType == PageTypeData)
            {
                dataPages++;
            }
            else if (!isKnownPageType)
            {
                suspectPages++;
            }

            int stringCount = 0;
            if (shouldExtract)
            {
                stringCount = DumpRecoveredStrings(stringDump, pageNumber, pageType, buffer.AsSpan(0, bytesRead));
                recoveredStrings += stringCount;
            }

            if (pageType == PageTypeData)
            {
                int relationId = GetDataPageRelationId(buffer.AsSpan(0, bytesRead));
                if (relationId >= 0)
                {
                    relationPageCounts[relationId] = relationPageCounts.GetValueOrDefault(relationId) + 1;
                }

                foreach (RecoveredRecord record in ExtractDataPageRecords(pageNumber, buffer.AsSpan(0, bytesRead)))
                {
                    tableWriter.Write(record);
                    recoveredRows++;
                }
            }

            string status = isKnownPageType ? "readable" : "suspect";
            int pageRelationId = pageType == PageTypeData ? GetDataPageRelationId(buffer.AsSpan(0, bytesRead)) : -1;
            pageReport.WriteLine($"{pageNumber},{offset},{pageType},{(pageRelationId >= 0 ? pageRelationId : "")},{status},{stringCount}");
        }

        tableWriter.Dispose();
        string relationSummaryPath = Path.Combine(_options.OutputDirectory, "relation_summary.csv");
        string metadataTablesPath = Path.Combine(_options.OutputDirectory, "metadata_tables.csv");
        string schemaColumnsPath = Path.Combine(_options.OutputDirectory, "schema_columns.csv");
        WriteRelationSummary(relationSummaryPath, metadata, relationPageCounts);
        metadata.WriteMetadataTables(metadataTablesPath);
        metadata.WriteSchemaColumns(schemaColumnsPath);

        Console.WriteLine("=== Hasil Pemindaian ===");
        Console.WriteLine($"Page terbaca          : {readablePages:N0}");
        Console.WriteLine($"Data page ditemukan   : {dataPages:N0}");
        Console.WriteLine($"Page mencurigakan     : {suspectPages:N0}");
        Console.WriteLine($"Page tidak terbaca    : {unreadablePages:N0}");
        Console.WriteLine($"String dipulihkan     : {recoveredStrings:N0}");
        Console.WriteLine($"Record CSV dipulihkan : {recoveredRows:N0}");
        Console.WriteLine($"Metadata relation     : {metadata.TableCount:N0}");
        Console.WriteLine();
        Console.WriteLine($"Laporan page          : {pageReportPath}");
        Console.WriteLine($"Teks hasil recovery   : {stringDumpPath}");
        Console.WriteLine($"CSV per tabel         : {tablesDirectory}");
        Console.WriteLine($"Ringkasan relation    : {relationSummaryPath}");
        Console.WriteLine($"Metadata dimuat       : {metadataTablesPath}");
        Console.WriteLine($"Schema kolom          : {schemaColumnsPath}");
    }

    private int ResolvePageSize(FileStream fs)
    {
        if (_options.ForcedPageSize is { } forced)
        {
            return ValidatePageSize(forced);
        }

        Span<byte> header = stackalloc byte[32];
        fs.Position = 0;
        int read = fs.Read(header);
        if (read >= 18 && header[0] == PageTypeHeader)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(16, 2));
            if (TryValidatePageSize(value, out int pageSize))
            {
                return pageSize;
            }
        }

        int guessed = GuessPageSize(fs);
        Console.WriteLine($"Header page rusak/tidak lengkap. Page size ditebak: {guessed:N0} bytes.");
        Console.WriteLine("Jika hasil tidak masuk akal, jalankan lagi dengan --page-size 1024/2048/4096/8192/16384/32768.");
        return guessed;
    }

    private static int GuessPageSize(FileStream fs)
    {
        long originalPosition = fs.Position;
        try
        {
            foreach (int size in CommonPageSizes)
            {
                if (LooksLikeFirebirdPageGrid(fs, size))
                {
                    return size;
                }
            }
        }
        finally
        {
            fs.Position = originalPosition;
        }

        return 4096;
    }

    private static bool LooksLikeFirebirdPageGrid(FileStream fs, int pageSize)
    {
        long totalPages = Math.Min(256, fs.Length / pageSize);
        if (totalPages < 2)
        {
            return false;
        }

        int knownTypes = 0;
        for (long page = 0; page < totalPages; page++)
        {
            fs.Position = page * pageSize;
            int value = fs.ReadByte();
            if (value >= 0 && IsKnownFirebirdPageType((byte)value))
            {
                knownTypes++;
            }
        }

        return knownTypes >= Math.Max(2, totalPages / 8);
    }

    private static int ValidatePageSize(int pageSize)
    {
        if (!TryValidatePageSize(pageSize, out int validated))
        {
            throw new ArgumentException("Page size Firebird biasanya 1024, 2048, 4096, 8192, 16384, atau 32768.");
        }

        return validated;
    }

    private static bool TryValidatePageSize(int pageSize, out int validated)
    {
        bool valid = pageSize is 1024 or 2048 or 4096 or 8192 or 16384 or 32768;
        validated = valid ? pageSize : 0;
        return valid;
    }

    private static int ReadPage(FileStream fs, long offset, byte[] buffer)
    {
        Array.Clear(buffer);
        fs.Position = offset;

        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = fs.Read(buffer, totalRead, buffer.Length - totalRead);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private int DumpRecoveredStrings(StreamWriter writer, long pageNumber, byte pageType, ReadOnlySpan<byte> page)
    {
        int count = 0;
        foreach (string value in ExtractAsciiStrings(page, _options.MinimumStringLength))
        {
            writer.Write(pageNumber);
            writer.Write('\t');
            writer.Write(pageType);
            writer.Write('\t');
            writer.WriteLine(value);
            count++;
        }

        foreach (string value in ExtractUtf16LeStrings(page, _options.MinimumStringLength))
        {
            writer.Write(pageNumber);
            writer.Write('\t');
            writer.Write(pageType);
            writer.Write("\tUTF16LE:");
            writer.WriteLine(value);
            count++;
        }

        return count;
    }

    private List<RecoveredRecord> ExtractDataPageRecords(long pageNumber, ReadOnlySpan<byte> page)
    {
        List<RecoveredRecord> records = [];
        if (page.Length < 24)
        {
            return records;
        }

        ushort relationId = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(0x14, 2));
        ushort count = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(0x16, 2));
        int tocStart = 0x18;
        int maxSlots = Math.Min(count, (page.Length - tocStart) / 4);

        for (int i = 0; i < maxSlots; i++)
        {
            int slotOffset = tocStart + (i * 4);
            ushort recordOffset = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(slotOffset, 2));
            ushort recordLength = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(slotOffset + 2, 2));

            if (recordLength == 0 || recordOffset >= page.Length || recordOffset + recordLength > page.Length)
            {
                if (_options.IncludeUnknownRows)
                {
                    records.Add(new RecoveredRecord(
                        relationId,
                        pageNumber,
                        i,
                        "unknown",
                        "invalid_record_slot",
                        new Dictionary<string, string>()));
                }

                continue;
            }

            ReadOnlySpan<byte> recordBytes = page.Slice(recordOffset, recordLength);
            TableMetadata? table = _metadata?.GetTable(relationId);
            Dictionary<string, string> decodedValues = table is null
                ? []
                : FirebirdRecordDecoder.TryDecode(recordBytes, table);
            List<string> values = ExtractAsciiStrings(recordBytes, _options.MinimumStringLength);
            values.AddRange(ExtractUtf16LeStrings(recordBytes, _options.MinimumStringLength));

            string rawText = values.Count == 0 ? "unknown" : string.Join(" | ", values.Distinct());
            string status = decodedValues.Count > 0
                ? "decoded_record"
                : values.Count == 0 ? "no_text_found" : "partial_text";

            if (!_options.IncludeUnknownRows && decodedValues.Count == 0 && values.Count == 0)
            {
                continue;
            }

            records.Add(new RecoveredRecord(
                relationId,
                pageNumber,
                i,
                rawText,
                status,
                decodedValues));
        }

        return records;
    }

    private static int GetDataPageRelationId(ReadOnlySpan<byte> page)
    {
        return page.Length >= 22 ? BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(0x14, 2)) : -1;
    }

    private static void WriteRelationSummary(string path, SchemaMetadata metadata, Dictionary<int, int> relationPageCounts)
    {
        using StreamWriter writer = new(path, false, Encoding.UTF8);
        writer.WriteLine("relation_id,table_name,metadata_found,data_page_count");

        foreach ((int relationId, int count) in relationPageCounts.OrderBy(pair => pair.Key))
        {
            TableMetadata table = metadata.GetTable(relationId);
            bool found = metadata.ContainsRelation(relationId);
            writer.Write(relationId);
            writer.Write(',');
            WriteCsvValue(writer, table.Name);
            writer.Write(',');
            writer.Write(found ? "yes" : "no");
            writer.Write(',');
            writer.WriteLine(count);
        }
    }

    private static void WriteCsvValue(StreamWriter writer, string value)
    {
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\""));
        writer.Write('"');
    }

    private static List<string> ExtractAsciiStrings(ReadOnlySpan<byte> data, int minimumLength)
    {
        List<string> results = [];
        StringBuilder current = new();
        for (int i = 0; i < data.Length; i++)
        {
            byte b = data[i];
            if (IsPrintableAscii(b))
            {
                current.Append((char)b);
                continue;
            }

            if (current.Length >= minimumLength)
            {
                results.Add(Sanitize(current.ToString()));
            }

            current.Clear();
        }

        if (current.Length >= minimumLength)
        {
            results.Add(Sanitize(current.ToString()));
        }

        return results;
    }

    private static List<string> ExtractUtf16LeStrings(ReadOnlySpan<byte> data, int minimumLength)
    {
        List<string> results = [];
        StringBuilder current = new();
        for (int i = 0; i + 1 < data.Length; i += 2)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(i, 2));
            if (value <= 0x7e && IsPrintableAscii((byte)value))
            {
                current.Append((char)value);
                continue;
            }

            if (current.Length >= minimumLength)
            {
                results.Add(Sanitize(current.ToString()));
            }

            current.Clear();
        }

        if (current.Length >= minimumLength)
        {
            results.Add(Sanitize(current.ToString()));
        }

        return results;
    }

    private static bool IsPrintableAscii(byte value)
    {
        return value is >= 32 and <= 126 || value is 9;
    }

    private static string Sanitize(string value)
    {
        return value.Replace('\t', ' ').Trim();
    }

    private static bool IsKnownFirebirdPageType(byte pageType)
    {
        return pageType is >= 1 and <= 15;
    }
}

public sealed record RecoveredRecord(
    int RelationId,
    long PageNumber,
    int RecordIndex,
    string RawText,
    string Status,
    IReadOnlyDictionary<string, string> DecodedValues);

public sealed class SchemaMetadata
{
    private readonly Dictionary<int, TableMetadata> _tables;

    private SchemaMetadata(Dictionary<int, TableMetadata> tables)
    {
        _tables = tables;
    }

    public int TableCount => _tables.Count;

    public IReadOnlyCollection<TableMetadata> Tables => _tables.Values;

    public static SchemaMetadata Load(RecoveryOptions options, string? fallbackDatabasePath = null)
    {
        Dictionary<int, TableMetadataBuilder> builders;
        if (!string.IsNullOrWhiteSpace(options.SchemaDatabasePath))
        {
            builders = LoadMetadataBuildersFromDatabase(options);
        }
        else if (!string.IsNullOrWhiteSpace(options.MetadataCsvPath))
        {
            builders = LoadMetadataBuilders(options.MetadataCsvPath);
        }
        else if (!string.IsNullOrWhiteSpace(fallbackDatabasePath))
        {
            builders = TryLoadMetadataBuildersFromTargetDatabase(options, fallbackDatabasePath);
        }
        else
        {
            builders = [];
        }

        ApplyRelationMap(builders, options.RelationMapCsvPath);

        Dictionary<int, TableMetadata> tables = builders.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Build());

        return new SchemaMetadata(tables);
    }

    private static Dictionary<int, TableMetadataBuilder> TryLoadMetadataBuildersFromTargetDatabase(
        RecoveryOptions options,
        string databasePath)
    {
        try
        {
            Dictionary<int, TableMetadataBuilder> builders = LoadMetadataBuildersFromDatabase(
                options.WithSchemaDatabasePath(databasePath));
            if (builders.Count > 0)
            {
                Console.WriteLine($"Metadata otomatis     : {builders.Count:N0} relation dari database target");
                return builders;
            }

            Console.WriteLine("Metadata otomatis     : engine Firebird tidak mengembalikan relation");
            return LoadFallbackMetadataBuilders(options, databasePath);
        }
        catch (Exception ex) when (ex is FbException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Console.WriteLine($"Metadata otomatis     : gagal dibaca dari database target ({ex.Message})");
            return LoadFallbackMetadataBuilders(options, databasePath);
        }
    }

    private static Dictionary<int, TableMetadataBuilder> LoadFallbackMetadataBuilders(
        RecoveryOptions options,
        string databasePath)
    {
        if (!options.NoSchemaSibling)
        {
            Dictionary<int, TableMetadataBuilder> siblingBuilders = TryLoadMetadataBuildersFromSiblingSchema(options, databasePath);
            if (siblingBuilders.Count > 0)
            {
                return siblingBuilders;
            }
        }

        Dictionary<int, TableMetadataBuilder> rawBuilders = LoadMetadataBuildersFromRawPages(options, databasePath);
        if (rawBuilders.Count > 0)
        {
            Console.WriteLine($"Metadata raw-page      : {rawBuilders.Count:N0} relation dari system table yang masih terbaca");
            return rawBuilders;
        }

        Console.WriteLine("Metadata raw-page      : tidak menemukan metadata system table yang cukup");
        Console.WriteLine("Metadata otomatis      : lanjut dengan UNKNOWN_RELATION_*");
        return [];
    }

    private static Dictionary<int, TableMetadataBuilder> TryLoadMetadataBuildersFromSiblingSchema(
        RecoveryOptions options,
        string databasePath)
    {
        foreach (string candidatePath in GetSiblingSchemaCandidates(databasePath))
        {
            try
            {
                Dictionary<int, TableMetadataBuilder> builders = LoadMetadataBuildersFromDatabase(
                    options.WithSchemaDatabasePath(candidatePath));
                if (builders.Count == 0)
                {
                    continue;
                }

                Console.WriteLine($"Metadata schema sibling: {builders.Count:N0} relation dari {candidatePath}");
                return builders;
            }
            catch (Exception ex) when (ex is FbException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Console.WriteLine($"Metadata schema sibling: gagal membaca {candidatePath} ({ex.Message})");
            }
        }

        return [];
    }

    private static IEnumerable<string> GetSiblingSchemaCandidates(string databasePath)
    {
        string? directory = Path.GetDirectoryName(databasePath);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            yield break;
        }

        string fileName = Path.GetFileName(databasePath);
        string extension = Path.GetExtension(databasePath);
        HashSet<string> yielded = new(StringComparer.OrdinalIgnoreCase);

        string oldName = fileName.Replace("new", "old", StringComparison.OrdinalIgnoreCase);
        if (!oldName.Equals(fileName, StringComparison.OrdinalIgnoreCase))
        {
            string candidate = Path.Combine(directory, oldName);
            if (File.Exists(candidate) && yielded.Add(candidate))
            {
                yield return candidate;
            }
        }

        foreach (string candidate in Directory.EnumerateFiles(directory, $"*old*{extension}"))
        {
            if (!Path.GetFullPath(candidate).Equals(Path.GetFullPath(databasePath), StringComparison.OrdinalIgnoreCase) &&
                yielded.Add(candidate))
            {
                yield return candidate;
            }
        }
    }

    private static Dictionary<int, TableMetadataBuilder> LoadMetadataBuildersFromRawPages(
        RecoveryOptions options,
        string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            return [];
        }

        using FileStream fs = new(databasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        int pageSize = options.ForcedPageSize ?? GuessPageSize(fs);
        long totalPages = (fs.Length + pageSize - 1) / pageSize;
        byte[] buffer = new byte[pageSize];
        Dictionary<int, string> relationNames = [];
        List<RawRelationField> relationFields = [];
        TableMetadata relationsTable = CreateRawRelationsTable();
        TableMetadata relationFieldsTable = CreateRawRelationFieldsTable();

        for (long pageNumber = 0; pageNumber < totalPages; pageNumber++)
        {
            int bytesRead = ReadPage(fs, pageNumber * pageSize, buffer);
            if (bytesRead < 24 || buffer[0] != 5)
            {
                continue;
            }

            int pageRelationId = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(0x14, 2));
            if (pageRelationId != 5 && pageRelationId != 6)
            {
                continue;
            }

            foreach (byte[] record in ExtractRawDataPageRecords(buffer.AsSpan(0, bytesRead)))
            {
                byte[] decompressed = FirebirdRecordDecoder.TryDecompress(record);
                if (decompressed.Length == 0)
                {
                    continue;
                }

                if (pageRelationId == 6)
                {
                    AddRawRelationMetadata(relationNames, record, relationsTable);
                }
                else
                {
                    AddRawRelationFieldMetadata(relationFields, record, relationFieldsTable);
                }
            }
        }

        Dictionary<string, List<RawRelationField>> fieldsByTable = relationFields
            .GroupBy(field => field.TableName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(field => field.OrdinalPosition)
                    .ThenBy(field => field.ColumnName, StringComparer.OrdinalIgnoreCase)
                    .DistinctBy(field => field.ColumnName, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        Dictionary<int, TableMetadataBuilder> builders = [];
        foreach ((int relationId, string tableName) in relationNames.OrderBy(pair => pair.Key))
        {
            TableMetadataBuilder builder = new(relationId, tableName);
            if (fieldsByTable.TryGetValue(tableName, out List<RawRelationField>? columns))
            {
                foreach (RawRelationField column in columns)
                {
                    builder.Columns.Add(ColumnMetadata.Legacy(column.ColumnName, column.OrdinalPosition));
                }
            }

            builders[relationId] = builder;
        }

        return builders;
    }

    private static TableMetadata CreateRawRelationsTable()
    {
        return new TableMetadata(6, "RDB$RELATIONS", [
            new("RDB$VIEW_BLR", 0, 261, 2, 8, null, 0, null, true, ""),
            new("RDB$VIEW_SOURCE", 1, 261, 1, 8, null, 0, null, true, ""),
            new("RDB$DESCRIPTION", 2, 261, 1, 8, null, 0, null, true, ""),
            new("RDB$RELATION_ID", 3, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$SYSTEM_FLAG", 4, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$DBKEY_LENGTH", 5, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$FORMAT", 6, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$FIELD_ID", 7, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$RELATION_NAME", 8, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$SECURITY_CLASS", 9, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$EXTERNAL_FILE", 10, 37, 0, 253, null, 0, null, true, ""),
            new("RDB$RUNTIME", 11, 261, 5, 8, null, 0, null, true, ""),
            new("RDB$EXTERNAL_DESCRIPTION", 12, 261, 8, 8, null, 0, null, true, ""),
            new("RDB$OWNER_NAME", 13, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$DEFAULT_CLASS", 14, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$FLAGS", 15, 7, 0, 2, null, 0, null, true, "")
        ]);
    }

    private static TableMetadata CreateRawRelationFieldsTable()
    {
        return new TableMetadata(5, "RDB$RELATION_FIELDS", [
            new("RDB$FIELD_NAME", 0, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$RELATION_NAME", 1, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$FIELD_SOURCE", 2, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$QUERY_NAME", 3, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$BASE_FIELD", 4, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$EDIT_STRING", 5, 37, 0, 125, null, 0, null, true, ""),
            new("RDB$FIELD_POSITION", 6, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$QUERY_HEADER", 7, 261, 1, 8, null, 0, null, true, ""),
            new("RDB$UPDATE_FLAG", 8, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$FIELD_ID", 9, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$VIEW_CONTEXT", 10, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$DESCRIPTION", 11, 261, 1, 8, null, 0, null, true, ""),
            new("RDB$DEFAULT_VALUE", 12, 261, 2, 8, null, 0, null, true, ""),
            new("RDB$SYSTEM_FLAG", 13, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$SECURITY_CLASS", 14, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$COMPLEX_NAME", 15, 14, 3, 31, null, 0, null, true, ""),
            new("RDB$NULL_FLAG", 16, 7, 0, 2, null, 0, null, true, ""),
            new("RDB$DEFAULT_SOURCE", 17, 261, 1, 8, null, 0, null, true, ""),
            new("RDB$COLLATION_ID", 18, 7, 0, 2, null, 0, null, true, "")
        ]);
    }

    private static void AddRawRelationMetadata(Dictionary<int, string> relationNames, byte[] record, TableMetadata table)
    {
        Dictionary<string, string> values = FirebirdRecordDecoder.TryDecode(record, table);
        if (!TryGetInt(values, "RDB$RELATION_ID", out int relationId) ||
            relationId < 128 ||
            !IsUserObjectFlag(values.GetValueOrDefault("RDB$SYSTEM_FLAG", "")))
        {
            return;
        }

        string tableName = CleanIdentifier(values.GetValueOrDefault("RDB$RELATION_NAME", ""));
        if (IsLikelyIdentifier(tableName) && !tableName.StartsWith("RDB$", StringComparison.OrdinalIgnoreCase))
        {
            relationNames.TryAdd(relationId, tableName);
        }
    }

    private static void AddRawRelationFieldMetadata(List<RawRelationField> relationFields, byte[] record, TableMetadata table)
    {
        Dictionary<string, string> values = FirebirdRecordDecoder.TryDecode(record, table);
        if (!TryGetInt(values, "RDB$FIELD_POSITION", out int ordinal) ||
            !IsUserObjectFlag(values.GetValueOrDefault("RDB$SYSTEM_FLAG", "")))
        {
            return;
        }

        string tableName = CleanIdentifier(values.GetValueOrDefault("RDB$RELATION_NAME", ""));
        string columnName = CleanIdentifier(values.GetValueOrDefault("RDB$FIELD_NAME", ""));
        if (IsLikelyIdentifier(tableName) &&
            IsLikelyIdentifier(columnName) &&
            !tableName.StartsWith("RDB$", StringComparison.OrdinalIgnoreCase) &&
            !columnName.StartsWith("RDB$", StringComparison.OrdinalIgnoreCase))
        {
            relationFields.Add(new RawRelationField(tableName, columnName, ordinal));
        }
    }

    private static bool IsUserObjectFlag(string value)
    {
        return string.IsNullOrWhiteSpace(value) || value == "0";
    }

    private static List<byte[]> ExtractRawDataPageRecords(ReadOnlySpan<byte> page)
    {
        List<byte[]> records = [];
        ushort count = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(0x16, 2));
        int tocStart = 0x18;
        int maxSlots = Math.Min(count, (page.Length - tocStart) / 4);

        for (int i = 0; i < maxSlots; i++)
        {
            int slotOffset = tocStart + (i * 4);
            ushort recordOffset = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(slotOffset, 2));
            ushort recordLength = BinaryPrimitives.ReadUInt16LittleEndian(page.Slice(slotOffset + 2, 2));
            if (recordLength == 0 || recordOffset >= page.Length || recordOffset + recordLength > page.Length)
            {
                continue;
            }

            records.Add(page.Slice(recordOffset, recordLength).ToArray());
        }

        return records;
    }

    private static int ReadPage(FileStream fs, long offset, byte[] buffer)
    {
        Array.Clear(buffer);
        fs.Position = offset;

        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = fs.Read(buffer, totalRead, buffer.Length - totalRead);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private static int GuessPageSize(FileStream fs)
    {
        long originalPosition = fs.Position;
        try
        {
            Span<byte> header = stackalloc byte[32];
            fs.Position = 0;
            int read = fs.Read(header);
            if (read >= 18 && header[0] == 1)
            {
                ushort value = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(16, 2));
                if (value is 1024 or 2048 or 4096 or 8192 or 16384 or 32768)
                {
                    return value;
                }
            }

            foreach (int size in new[] { 1024, 2048, 4096, 8192, 16384, 32768 })
            {
                if (LooksLikeFirebirdPageGrid(fs, size))
                {
                    return size;
                }
            }
        }
        finally
        {
            fs.Position = originalPosition;
        }

        return 4096;
    }

    private static bool LooksLikeFirebirdPageGrid(FileStream fs, int pageSize)
    {
        long totalPages = Math.Min(256, fs.Length / pageSize);
        if (totalPages < 2)
        {
            return false;
        }

        int knownTypes = 0;
        for (long page = 0; page < totalPages; page++)
        {
            fs.Position = page * pageSize;
            int value = fs.ReadByte();
            if (value is >= 1 and <= 15)
            {
                knownTypes++;
            }
        }

        return knownTypes >= Math.Max(2, totalPages / 8);
    }

    private static List<string> ExtractIdentifiers(ReadOnlySpan<byte> data)
    {
        List<string> identifiers = [];
        foreach (string value in ExtractAsciiStrings(data, 1))
        {
            string identifier = CleanIdentifier(value);
            if (IsLikelyIdentifier(identifier) && !identifiers.Contains(identifier, StringComparer.OrdinalIgnoreCase))
            {
                identifiers.Add(identifier);
            }
        }

        return identifiers;
    }

    private static List<string> ExtractAsciiStrings(ReadOnlySpan<byte> data, int minimumLength)
    {
        List<string> results = [];
        StringBuilder current = new();
        for (int i = 0; i < data.Length; i++)
        {
            byte value = data[i];
            if (value is >= 32 and <= 126)
            {
                current.Append((char)value);
                continue;
            }

            if (current.Length >= minimumLength)
            {
                results.Add(current.ToString().Trim());
            }

            current.Clear();
        }

        if (current.Length >= minimumLength)
        {
            results.Add(current.ToString().Trim());
        }

        return results;
    }

    private static bool IsLikelyIdentifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 63)
        {
            return false;
        }

        return value.All(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '$');
    }

    private sealed record RawRelationField(string TableName, string ColumnName, int OrdinalPosition);

    private static int IndexOfAscii(byte[] data, string value)
    {
        byte[] needle = Encoding.Default.GetBytes(value);
        for (int i = 0; i <= data.Length - needle.Length; i++)
        {
            bool matched = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (data[i + j] != needle[j])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                return i;
            }
        }

        return -1;
    }

    private static Dictionary<int, TableMetadataBuilder> LoadMetadataBuildersFromDatabase(RecoveryOptions options)
    {
        if (!File.Exists(options.SchemaDatabasePath))
        {
            throw new FileNotFoundException("Database schema tidak ditemukan.", options.SchemaDatabasePath);
        }

        string? isqlPath = ResolveIsqlPath(options.SchemaIsqlPath);
        if (!string.IsNullOrWhiteSpace(isqlPath) && string.IsNullOrWhiteSpace(options.SchemaClientLibrary))
        {
            return LoadMetadataBuildersWithIsql(options, isqlPath);
        }

        FbConnectionStringBuilder builder = new()
        {
            Database = options.SchemaDatabasePath,
            UserID = options.SchemaUser,
            Password = options.SchemaPassword,
            ServerType = FbServerType.Embedded,
            Charset = "NONE"
        };

        if (!string.IsNullOrWhiteSpace(options.SchemaClientLibrary))
        {
            builder.ClientLibrary = options.SchemaClientLibrary;
        }

        Dictionary<int, TableMetadataBuilder> builders = [];
        using FbConnection connection = new(builder.ToString());
        connection.Open();

        using FbCommand command = connection.CreateCommand();
        command.CommandText = """
            select
                r.rdb$relation_id,
                trim(r.rdb$relation_name) as table_name,
                trim(rf.rdb$field_name) as column_name,
                rf.rdb$field_position,
                f.rdb$field_type,
                f.rdb$field_sub_type,
                f.rdb$field_length,
                f.rdb$field_precision,
                f.rdb$field_scale,
                f.rdb$character_length,
                f.rdb$null_flag,
                rf.rdb$null_flag,
                trim(coalesce(f.rdb$default_source, rf.rdb$default_source, '')) as default_source
            from rdb$relations r
            join rdb$relation_fields rf on rf.rdb$relation_name = r.rdb$relation_name
            join rdb$fields f on f.rdb$field_name = rf.rdb$field_source
            where coalesce(r.rdb$system_flag, 0) = 0
            order by r.rdb$relation_id, rf.rdb$field_position
            """;

        using FbDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            int relationId = Convert.ToInt32(reader.GetValue(0));
            string tableName = Convert.ToString(reader.GetValue(1))?.Trim() ?? "";
            string columnName = Convert.ToString(reader.GetValue(2))?.Trim() ?? "";
            int ordinal = Convert.ToInt32(reader.GetValue(3));
            int fieldType = Convert.ToInt32(reader.GetValue(4));
            int fieldSubType = reader.IsDBNull(5) ? 0 : Convert.ToInt32(reader.GetValue(5));
            int fieldLength = reader.IsDBNull(6) ? 0 : Convert.ToInt32(reader.GetValue(6));
            int? precision = reader.IsDBNull(7) ? null : Convert.ToInt32(reader.GetValue(7));
            int scale = reader.IsDBNull(8) ? 0 : Convert.ToInt32(reader.GetValue(8));
            int? characterLength = reader.IsDBNull(9) ? null : Convert.ToInt32(reader.GetValue(9));
            bool nullable = reader.IsDBNull(10) && reader.IsDBNull(11);
            string defaultSource = reader.IsDBNull(12) ? "" : Convert.ToString(reader.GetValue(12))?.Trim() ?? "";

            if (!builders.TryGetValue(relationId, out TableMetadataBuilder? tableBuilder))
            {
                tableBuilder = new TableMetadataBuilder(relationId, tableName);
                builders.Add(relationId, tableBuilder);
            }

            tableBuilder.Columns.Add(new ColumnMetadata(
                columnName,
                ordinal,
                fieldType,
                fieldSubType,
                fieldLength,
                precision,
                scale,
                characterLength,
                nullable,
                defaultSource));
        }

        return builders;
    }

    private static Dictionary<int, TableMetadataBuilder> LoadMetadataBuildersWithIsql(RecoveryOptions options, string isqlPath)
    {
        string sqlPath = Path.Combine(Path.GetTempPath(), $"fb_schema_{Guid.NewGuid():N}.sql");
        try
        {
            File.WriteAllText(sqlPath, """
                set list on;
                set heading off;
                select
                    r.rdb$relation_id as relation_id,
                    trim(r.rdb$relation_name) as table_name,
                    trim(rf.rdb$field_name) as column_name,
                    rf.rdb$field_position as ordinal_position,
                    f.rdb$field_type as field_type,
                    f.rdb$field_sub_type as field_sub_type,
                    f.rdb$field_length as field_length,
                    f.rdb$field_precision as field_precision,
                    f.rdb$field_scale as field_scale,
                    f.rdb$character_length as char_len,
                    f.rdb$null_flag as field_null_flag,
                    rf.rdb$null_flag as relation_null_flag,
                    trim(coalesce(f.rdb$default_source, rf.rdb$default_source, '')) as default_source
                from rdb$relations r
                join rdb$relation_fields rf on rf.rdb$relation_name = r.rdb$relation_name
                join rdb$fields f on f.rdb$field_name = rf.rdb$field_source
                where coalesce(r.rdb$system_flag, 0) = 0
                order by r.rdb$relation_id, rf.rdb$field_position;
                """, Encoding.ASCII);

            ProcessStartInfo startInfo = new()
            {
                FileName = isqlPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-user");
            startInfo.ArgumentList.Add(options.SchemaUser);
            startInfo.ArgumentList.Add("-password");
            startInfo.ArgumentList.Add(options.SchemaPassword);
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(sqlPath);
            startInfo.ArgumentList.Add(options.SchemaDatabasePath!);

            using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Gagal menjalankan isql.");
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"isql gagal membaca schema: {error.Trim()} {output.Trim()}");
            }

            return ParseIsqlListOutput(output);
        }
        finally
        {
            try
            {
                if (File.Exists(sqlPath))
                {
                    File.Delete(sqlPath);
                }
            }
            catch
            {
                // Temp cleanup failure is not important for recovery output.
            }
        }
    }

    private static Dictionary<int, TableMetadataBuilder> ParseIsqlListOutput(string output)
    {
        Dictionary<int, TableMetadataBuilder> builders = [];
        Dictionary<string, string> current = new(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string line = rawLine.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                AddIsqlRecord(builders, current);
                current.Clear();
                continue;
            }

            int split = line.IndexOf(' ');
            if (split <= 0)
            {
                continue;
            }

            string key = line[..split].Trim();
            string value = line[split..].Trim();
            current[key] = value == "<null>" ? "" : value;
        }

        AddIsqlRecord(builders, current);
        return builders;
    }

    private static void AddIsqlRecord(Dictionary<int, TableMetadataBuilder> builders, Dictionary<string, string> record)
    {
        if (!TryGetInt(record, "RELATION_ID", out int relationId) ||
            !TryGetInt(record, "ORDINAL_POSITION", out int ordinal) ||
            !TryGetInt(record, "FIELD_TYPE", out int fieldType))
        {
            return;
        }

        string tableName = record.GetValueOrDefault("TABLE_NAME", "").Trim();
        string columnName = record.GetValueOrDefault("COLUMN_NAME", "").Trim();
        int fieldSubType = TryGetInt(record, "FIELD_SUB_TYPE", out int parsedSubType) ? parsedSubType : 0;
        int fieldLength = TryGetInt(record, "FIELD_LENGTH", out int parsedLength) ? parsedLength : 0;
        int? precision = TryGetInt(record, "FIELD_PRECISION", out int parsedPrecision) ? parsedPrecision : null;
        int scale = TryGetInt(record, "FIELD_SCALE", out int parsedScale) ? parsedScale : 0;
        int? charLen = TryGetInt(record, "CHAR_LEN", out int parsedCharLen) ? parsedCharLen : null;
        bool nullable = string.IsNullOrWhiteSpace(record.GetValueOrDefault("FIELD_NULL_FLAG", "")) &&
            string.IsNullOrWhiteSpace(record.GetValueOrDefault("RELATION_NULL_FLAG", ""));
        string defaultSource = record.GetValueOrDefault("DEFAULT_SOURCE", "").Trim();

        if (!builders.TryGetValue(relationId, out TableMetadataBuilder? builder))
        {
            builder = new TableMetadataBuilder(relationId, tableName);
            builders.Add(relationId, builder);
        }

        builder.Columns.Add(new ColumnMetadata(
            columnName,
            ordinal,
            fieldType,
            fieldSubType,
            fieldLength,
            precision,
            scale,
            charLen,
            nullable,
            defaultSource));
    }

    private static bool TryGetInt(Dictionary<string, string> values, string key, out int value)
    {
        value = 0;
        return values.TryGetValue(key, out string? raw) && int.TryParse(raw, out value);
    }

    private static string? ResolveIsqlPath(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return File.Exists(configuredPath) ? configuredPath : throw new FileNotFoundException("isql.exe tidak ditemukan.", configuredPath);
        }

        string defaultPath = @"C:\Program Files (x86)\Firebird\Firebird_2_5\bin\isql.exe";
        return File.Exists(defaultPath) ? defaultPath : null;
    }

    private static Dictionary<int, TableMetadataBuilder> LoadMetadataBuilders(string? metadataCsvPath)
    {
        if (string.IsNullOrWhiteSpace(metadataCsvPath))
        {
            return [];
        }

        if (!File.Exists(metadataCsvPath))
        {
            throw new FileNotFoundException("File metadata CSV tidak ditemukan.", metadataCsvPath);
        }

        Dictionary<int, TableMetadataBuilder> builders = [];
        foreach (string line in File.ReadLines(metadataCsvPath))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string[] parts = SplitCsvLine(line);
            if (parts.Length == 1 && parts[0].Contains(',', StringComparison.Ordinal))
            {
                parts = SplitCsvLine(parts[0]);
            }

            if (parts.Length < 4 || !int.TryParse(parts[0], out int relationId))
            {
                continue;
            }

            string tableName = CleanIdentifier(parts[1]);
            string columnName = CleanIdentifier(parts[2]);
            int ordinal = int.TryParse(parts[3], out int parsedOrdinal) ? parsedOrdinal : int.MaxValue;

            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
            {
                continue;
            }

            if (!builders.TryGetValue(relationId, out TableMetadataBuilder? builder))
            {
                builder = new TableMetadataBuilder(relationId, tableName);
                builders.Add(relationId, builder);
            }

            builder.Columns.Add(ColumnMetadata.Legacy(columnName, ordinal));
        }

        return builders;
    }

    private static void ApplyRelationMap(Dictionary<int, TableMetadataBuilder> builders, string? relationMapCsvPath)
    {
        if (string.IsNullOrWhiteSpace(relationMapCsvPath))
        {
            return;
        }

        if (!File.Exists(relationMapCsvPath))
        {
            throw new FileNotFoundException("File relation map CSV tidak ditemukan.", relationMapCsvPath);
        }

        Dictionary<string, TableMetadataBuilder> byTableName = builders.Values
            .GroupBy(builder => builder.TableName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (string line in File.ReadLines(relationMapCsvPath))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string[] parts = SplitCsvLine(line);
            if (parts.Length < 2 || !int.TryParse(parts[0], out int corruptRelationId))
            {
                continue;
            }

            string tableName = CleanIdentifier(parts[1]);
            if (string.IsNullOrWhiteSpace(tableName))
            {
                continue;
            }

            TableMetadataBuilder mapped = new(corruptRelationId, tableName);
            if (byTableName.TryGetValue(tableName, out TableMetadataBuilder? source))
            {
                mapped.Columns.AddRange(source.Columns);
            }

            builders[corruptRelationId] = mapped;
        }
    }

    public TableMetadata GetTable(int relationId)
    {
        if (_tables.TryGetValue(relationId, out TableMetadata? table))
        {
            return table;
        }

        return new TableMetadata(relationId, $"UNKNOWN_RELATION_{relationId}", []);
    }

    public bool ContainsRelation(int relationId)
    {
        return _tables.ContainsKey(relationId);
    }

    public void WriteMetadataTables(string path)
    {
        using StreamWriter writer = new(path, false, Encoding.UTF8);
        writer.WriteLine("relation_id,table_name,column_count");
        foreach (TableMetadata table in _tables.Values.OrderBy(table => table.RelationId))
        {
            writer.Write(table.RelationId);
            writer.Write(',');
            WriteCsvValue(writer, table.Name);
            writer.Write(',');
            writer.WriteLine(table.Columns.Count);
        }
    }

    public void WriteSchemaColumns(string path)
    {
        using StreamWriter writer = new(path, false, Encoding.UTF8);
        writer.WriteLine("relation_id,table_name,ordinal_position,column_name,type_name,field_type,field_sub_type,field_length,precision,scale,character_length,nullable,default_source");

        foreach (TableMetadata table in _tables.Values.OrderBy(table => table.RelationId))
        {
            foreach (ColumnMetadata column in table.Columns.OrderBy(column => column.OrdinalPosition))
            {
                writer.Write(table.RelationId);
                writer.Write(',');
                WriteCsvValue(writer, table.Name);
                writer.Write(',');
                writer.Write(column.OrdinalPosition);
                writer.Write(',');
                WriteCsvValue(writer, column.Name);
                writer.Write(',');
                WriteCsvValue(writer, column.TypeName);
                writer.Write(',');
                writer.Write(column.FieldType);
                writer.Write(',');
                writer.Write(column.FieldSubType);
                writer.Write(',');
                writer.Write(column.FieldLength);
                writer.Write(',');
                writer.Write(column.Precision?.ToString() ?? "");
                writer.Write(',');
                writer.Write(column.Scale);
                writer.Write(',');
                writer.Write(column.CharacterLength?.ToString() ?? "");
                writer.Write(',');
                writer.Write(column.Nullable ? "yes" : "no");
                writer.Write(',');
                WriteCsvValue(writer, column.DefaultSource);
                writer.WriteLine();
            }
        }
    }

    private static void WriteCsvValue(StreamWriter writer, string value)
    {
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\""));
        writer.Write('"');
    }

    private static string[] SplitCsvLine(string line)
    {
        List<string> fields = [];
        StringBuilder current = new();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' && inQuotes && i + 1 < line.Length && line[i + 1] == '"')
            {
                current.Append('"');
                i++;
            }
            else if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields.ToArray();
    }

    private static string CleanIdentifier(string value)
    {
        return value.Trim().Trim('"').Trim();
    }

    private sealed class TableMetadataBuilder
    {
        public TableMetadataBuilder(int relationId, string tableName)
        {
            RelationId = relationId;
            TableName = tableName;
        }

        public int RelationId { get; }
        public string TableName { get; }
        public List<ColumnMetadata> Columns { get; } = [];

        public TableMetadata Build()
        {
            return new TableMetadata(
                RelationId,
                TableName,
                Columns
                    .OrderBy(column => column.OrdinalPosition)
                    .ThenBy(column => column.Name, StringComparer.OrdinalIgnoreCase)
                    .DistinctBy(column => column.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray());
        }
    }
}

public sealed record ColumnMetadata(
    string Name,
    int OrdinalPosition,
    int FieldType,
    int FieldSubType,
    int FieldLength,
    int? Precision,
    int Scale,
    int? CharacterLength,
    bool Nullable,
    string DefaultSource)
{
    public static ColumnMetadata Legacy(string name, int ordinalPosition)
    {
        return new ColumnMetadata(name, ordinalPosition, 0, 0, 0, null, 0, null, true, "");
    }

    public bool IsText => FieldType is 14 or 37 or 40 || FieldType == 261 && FieldSubType == 1 || FieldType == 0;

    public string TypeName => FieldType switch
    {
        7 => "SMALLINT",
        8 => "INTEGER",
        10 => "FLOAT",
        12 => "DATE",
        13 => "TIME",
        14 => CharacterLength is > 0 ? $"CHAR({CharacterLength})" : $"CHAR({FieldLength})",
        16 => FieldSubType is 1 or 2 ? $"NUMERIC/DECIMAL({Precision ?? 18},{-Scale})" : "BIGINT",
        23 => "BOOLEAN",
        27 => "DOUBLE PRECISION",
        35 => "TIMESTAMP",
        37 => CharacterLength is > 0 ? $"VARCHAR({CharacterLength})" : $"VARCHAR({FieldLength})",
        40 => "CSTRING",
        45 => "BLOB_ID",
        261 => FieldSubType == 1 ? "BLOB SUB_TYPE TEXT" : $"BLOB SUB_TYPE {FieldSubType}",
        _ => FieldType == 0 ? "UNKNOWN" : $"FIELD_TYPE_{FieldType}"
    };
}

public sealed record TableMetadata(int RelationId, string Name, IReadOnlyList<ColumnMetadata> Columns);

public static class FirebirdRecordDecoder
{
    private const ushort RhdFragment = 0x04;
    private const ushort RhdIncomplete = 0x08;
    private const ushort RhdBlob = 0x10;
    private const ushort RhdDelta = 0x20;

    public static Dictionary<string, string> TryDecode(ReadOnlySpan<byte> recordBytes, TableMetadata table)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        if (recordBytes.Length < 13 || table.Columns.Count == 0)
        {
            return values;
        }

        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(recordBytes.Slice(10, 2));
        if ((flags & (RhdFragment | RhdIncomplete | RhdBlob | RhdDelta)) != 0)
        {
            return values;
        }

        byte[] uncompressed = TryDecompress(recordBytes);
        if (uncompressed.Length == 0)
        {
            return values;
        }

        int nullBitmapLength = Math.Max(4, ((table.Columns.Count + 31) / 32) * 4);
        if (uncompressed.Length < nullBitmapLength)
        {
            return values;
        }

        Dictionary<string, FieldLayout> layouts = BuildFieldLayouts(table.Columns, nullBitmapLength);
        foreach (ColumnMetadata column in table.Columns.OrderBy(column => column.OrdinalPosition))
        {
            if (IsNull(uncompressed, column.OrdinalPosition))
            {
                values[column.Name] = "";
                continue;
            }

            if (!layouts.TryGetValue(column.Name, out FieldLayout layout) ||
                layout.Offset < 0 ||
                layout.Offset >= uncompressed.Length)
            {
                continue;
            }

            if (TryDecodeField(uncompressed, column, layout.Offset, out string decoded))
            {
                values[column.Name] = decoded;
            }
        }

        return values;
    }

    public static byte[] TryDecompress(ReadOnlySpan<byte> recordBytes)
    {
        if (recordBytes.Length < 13)
        {
            return [];
        }

        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(recordBytes.Slice(10, 2));
        if ((flags & (RhdFragment | RhdIncomplete | RhdBlob | RhdDelta)) != 0)
        {
            return [];
        }

        return DecompressRecord(recordBytes[13..]);
    }

    private static byte[] DecompressRecord(ReadOnlySpan<byte> compressed)
    {
        List<byte> output = new();
        int index = 0;
        while (index < compressed.Length)
        {
            sbyte control = unchecked((sbyte)compressed[index++]);
            if (control > 0)
            {
                int count = Math.Min(control, compressed.Length - index);
                for (int i = 0; i < count; i++)
                {
                    output.Add(compressed[index++]);
                }
            }
            else if (control < 0)
            {
                if (index >= compressed.Length)
                {
                    break;
                }

                byte value = compressed[index++];
                for (int i = 0; i < -control; i++)
                {
                    output.Add(value);
                }
            }
            else
            {
                break;
            }
        }

        return output.ToArray();
    }

    private static Dictionary<string, FieldLayout> BuildFieldLayouts(IReadOnlyList<ColumnMetadata> columns, int startOffset)
    {
        Dictionary<string, FieldLayout> layouts = new(StringComparer.OrdinalIgnoreCase);
        int offset = startOffset;

        foreach (ColumnMetadata column in columns.OrderBy(column => column.OrdinalPosition))
        {
            int alignment = GetAlignment(column);
            offset = Align(offset, alignment);
            int length = GetStorageLength(column);
            layouts[column.Name] = new FieldLayout(offset, length);
            offset += length;
        }

        return layouts;
    }

    private static bool TryDecodeField(byte[] data, ColumnMetadata column, int offset, out string decoded)
    {
        decoded = "";
        try
        {
            switch (column.FieldType)
            {
                case 7:
                    if (offset + 2 > data.Length) return false;
                    decoded = FormatScaled(BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset, 2)), column.Scale);
                    return true;

                case 8:
                    if (offset + 4 > data.Length) return false;
                    decoded = FormatScaled(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4)), column.Scale);
                    return true;

                case 16:
                    if (offset + 8 > data.Length) return false;
                    decoded = FormatScaled(BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(offset, 8)), column.Scale);
                    return true;

                case 10:
                    if (offset + 4 > data.Length) return false;
                    decoded = BitConverter.ToSingle(data, offset).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return true;

                case 27:
                    if (offset + 8 > data.Length) return false;
                    decoded = BitConverter.ToDouble(data, offset).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return true;

                case 12:
                    if (offset + 4 > data.Length) return false;
                    DateTime dateOnly = DecodeDate(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4)));
                    if (!IsReasonableDate(dateOnly)) return false;
                    decoded = dateOnly.ToString("yyyy-MM-dd");
                    return true;

                case 13:
                    if (offset + 4 > data.Length) return false;
                    decoded = DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4))).ToString(@"hh\:mm\:ss\.ffff");
                    return true;

                case 35:
                    if (offset + 8 > data.Length) return false;
                    DateTime date = DecodeDate(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4)));
                    TimeSpan time = DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4, 4)));
                    if (!IsReasonableDate(date)) return false;
                    decoded = date.Add(time).ToString("yyyy-MM-dd HH:mm:ss.ffff");
                    return true;

                case 14:
                    return TryDecodeFixedText(data, offset, column.FieldLength, out decoded);

                case 37:
                case 40:
                    return TryDecodeVaryingText(data, offset, column.FieldLength, out decoded);

                case 23:
                    if (offset + 1 > data.Length) return false;
                    decoded = data[offset] == 0 ? "false" : "true";
                    return true;

                case 261:
                case 45:
                    if (offset + 8 > data.Length) return false;
                    uint page = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
                    uint id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4, 4));
                    decoded = $"BLOB:{page}:{id}";
                    return true;

                default:
                    return false;
            }
        }
        catch
        {
            decoded = "";
            return false;
        }
    }

    private static bool TryDecodeFixedText(byte[] data, int offset, int length, out string decoded)
    {
        decoded = "";
        if (length <= 0 || offset + length > data.Length)
        {
            return false;
        }

        decoded = Encoding.Default.GetString(data, offset, length).TrimEnd('\0', ' ');
        return true;
    }

    private static bool TryDecodeVaryingText(byte[] data, int offset, int maxLength, out string decoded)
    {
        decoded = "";
        if (offset + 2 > data.Length)
        {
            return false;
        }

        int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2));
        if (length < 0 || length > maxLength || offset + 2 + length > data.Length)
        {
            return false;
        }

        decoded = Encoding.Default.GetString(data, offset + 2, length).TrimEnd('\0');
        return true;
    }

    private static string FormatScaled(long value, int scale)
    {
        if (scale >= 0)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        decimal divisor = 1m;
        for (int i = 0; i < -scale; i++)
        {
            divisor *= 10m;
        }

        return (value / divisor).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static DateTime DecodeDate(int firebirdDate)
    {
        return new DateTime(1858, 11, 17).AddDays(firebirdDate);
    }

    private static TimeSpan DecodeTime(uint firebirdTime)
    {
        return TimeSpan.FromTicks(firebirdTime * 1000L);
    }

    private static bool IsReasonableDate(DateTime value)
    {
        return value.Year is >= 1970 and <= 2100;
    }

    private static bool IsNull(byte[] data, int ordinalPosition)
    {
        int byteIndex = ordinalPosition / 8;
        int bit = ordinalPosition % 8;
        return byteIndex < data.Length && (data[byteIndex] & (1 << bit)) != 0;
    }

    private static int GetStorageLength(ColumnMetadata column)
    {
        return column.FieldType switch
        {
            7 => 2,
            8 or 10 or 12 or 13 => 4,
            16 or 27 or 35 or 45 or 261 => 8,
            14 => column.FieldLength,
            37 or 40 => column.FieldLength + 2,
            23 => 1,
            _ => Math.Max(column.FieldLength, 0)
        };
    }

    private static int GetAlignment(ColumnMetadata column)
    {
        return column.FieldType switch
        {
            7 => 2,
            37 or 40 => 2,
            8 or 10 or 12 or 13 => 4,
            16 or 27 or 35 or 45 or 261 => 4,
            _ => 1
        };
    }

    private static int Align(int value, int alignment)
    {
        if (alignment <= 1)
        {
            return value;
        }

        int remainder = value % alignment;
        return remainder == 0 ? value : value + alignment - remainder;
    }

    private readonly record struct FieldLayout(int Offset, int Length);
}

public sealed class CsvTableWriter : IDisposable
{
    private readonly string _directory;
    private readonly SchemaMetadata _metadata;
    private readonly Dictionary<int, StreamWriter> _writers = [];
    private readonly HashSet<int> _headersWritten = [];

    public CsvTableWriter(string directory, SchemaMetadata metadata)
    {
        _directory = directory;
        _metadata = metadata;
    }

    public void Write(RecoveredRecord record)
    {
        TableMetadata table = _metadata.GetTable(record.RelationId);
        StreamWriter writer = GetWriter(table);
        Dictionary<string, string> inferredValues = InferColumnValues(table, record.RawText);

        writer.Write(record.PageNumber);
        writer.Write(',');
        writer.Write(record.RecordIndex);
        writer.Write(',');
        writer.Write(record.RelationId);
        writer.Write(',');
        WriteCsvValue(writer, record.Status);
        writer.Write(',');
        WriteCsvValue(writer, record.RawText);

        foreach (ColumnMetadata column in table.Columns)
        {
            writer.Write(',');
            string value = record.DecodedValues.TryGetValue(column.Name, out string? decoded)
                ? decoded
                : inferredValues.GetValueOrDefault(column.Name, "unknown");
            WriteCsvValue(writer, value);
        }

        writer.WriteLine();
    }

    private static Dictionary<string, string> InferColumnValues(TableMetadata table, string rawText)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(rawText) || rawText.Equals("unknown", StringComparison.OrdinalIgnoreCase))
        {
            return values;
        }

        List<string> segments = rawText
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<ColumnMetadata> textColumns = table.Columns
            .Where(column => column.IsText)
            .OrderBy(column => column.OrdinalPosition)
            .ToList();

        int count = Math.Min(segments.Count, textColumns.Count);
        for (int i = 0; i < count; i++)
        {
            values[textColumns[i].Name] = segments[i];
        }

        return values;
    }

    private StreamWriter GetWriter(TableMetadata table)
    {
        if (_writers.TryGetValue(table.RelationId, out StreamWriter? existing))
        {
            return existing;
        }

        string fileName = MakeSafeFileName(table.Name) + ".csv";
        string path = Path.Combine(_directory, fileName);
        StreamWriter writer = new(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        _writers.Add(table.RelationId, writer);
        WriteHeader(writer, table);
        _headersWritten.Add(table.RelationId);
        return writer;
    }

    private static void WriteHeader(StreamWriter writer, TableMetadata table)
    {
        writer.Write("__page_number,__record_index,__relation_id,__status,__raw_text");
        foreach (ColumnMetadata column in table.Columns)
        {
            writer.Write(',');
            WriteCsvValue(writer, column.Name);
        }

        writer.WriteLine();
    }

    private static void WriteCsvValue(StreamWriter writer, string value)
    {
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\""));
        writer.Write('"');
    }

    private static string MakeSafeFileName(string name)
    {
        StringBuilder builder = new();
        foreach (char c in name)
        {
            builder.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
        }

        return builder.Length == 0 ? "unknown" : builder.ToString();
    }

    public void Dispose()
    {
        foreach (StreamWriter writer in _writers.Values)
        {
            writer.Dispose();
        }
    }
}

public sealed class DirectDatabaseExporter
{
    private readonly RecoveryOptions _options;

    public DirectDatabaseExporter(RecoveryOptions options)
    {
        _options = options;
    }

    public void Export(string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            throw new FileNotFoundException("File database tidak ditemukan.", databasePath);
        }

        Directory.CreateDirectory(_options.OutputDirectory);
        string tablesDirectory = Path.Combine(_options.OutputDirectory, "tables");
        Directory.CreateDirectory(tablesDirectory);

        RecoveryOptions schemaOptions = _options.SchemaDatabasePath is null
            ? _options.WithSchemaDatabasePath(databasePath)
            : _options;
        SchemaMetadata metadata = SchemaMetadata.Load(schemaOptions);

        string schemaColumnsPath = Path.Combine(_options.OutputDirectory, "schema_columns.csv");
        string metadataTablesPath = Path.Combine(_options.OutputDirectory, "metadata_tables.csv");
        metadata.WriteSchemaColumns(schemaColumnsPath);
        metadata.WriteMetadataTables(metadataTablesPath);

        using FbConnection connection = new(BuildConnectionString(databasePath));
        connection.Open();

        int tableCount = 0;
        long rowCount = 0;
        foreach (TableMetadata table in metadata.Tables.OrderBy(table => table.RelationId))
        {
            long exported = ExportTable(connection, table, tablesDirectory);
            rowCount += exported;
            tableCount++;
            Console.WriteLine($"{table.Name}: {exported:N0} rows");
        }

        Console.WriteLine();
        Console.WriteLine("=== Hasil Direct Export ===");
        Console.WriteLine($"Database              : {databasePath}");
        Console.WriteLine($"Output                : {_options.OutputDirectory}");
        Console.WriteLine($"Tabel diekspor        : {tableCount:N0}");
        Console.WriteLine($"Total row             : {rowCount:N0}");
        Console.WriteLine($"CSV per tabel         : {tablesDirectory}");
        Console.WriteLine($"Schema kolom          : {schemaColumnsPath}");
        Console.WriteLine($"Metadata dimuat       : {metadataTablesPath}");
    }

    private string BuildConnectionString(string databasePath)
    {
        FbConnectionStringBuilder builder = new()
        {
            Database = databasePath,
            UserID = _options.SchemaUser,
            Password = _options.SchemaPassword,
            DataSource = "localhost",
            ServerType = FbServerType.Default,
            Charset = "NONE",
            Pooling = false
        };

        string? clientLibrary = _options.SchemaClientLibrary;
        if (string.IsNullOrWhiteSpace(clientLibrary))
        {
            string localClient = Path.Combine(Environment.CurrentDirectory, "fbclient.dll");
            if (File.Exists(localClient))
            {
                clientLibrary = localClient;
            }
        }

        if (!string.IsNullOrWhiteSpace(clientLibrary))
        {
            builder.ClientLibrary = clientLibrary;
        }

        return builder.ToString();
    }

    private static long ExportTable(FbConnection connection, TableMetadata table, string tablesDirectory)
    {
        string path = Path.Combine(tablesDirectory, MakeSafeFileName(table.Name) + ".csv");
        using StreamWriter writer = new(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        WriteHeader(writer, table.Columns);

        using FbCommand command = connection.CreateCommand();
        command.CommandTimeout = 0;
        command.CommandText = $"select * from {QuoteIdentifier(table.Name)}";

        long rows = 0;
        using FbDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (i > 0)
                {
                    writer.Write(',');
                }

                WriteCsvValue(writer, FormatValue(reader, i));
            }

            writer.WriteLine();
            rows++;
        }

        return rows;
    }

    private static string FormatValue(FbDataReader reader, int index)
    {
        if (reader.IsDBNull(index))
        {
            return "";
        }

        object value = reader.GetValue(index);
        return value switch
        {
            DateTime dateTime => dateTime.ToString("yyyy-MM-dd HH:mm:ss"),
            byte[] bytes => Convert.ToBase64String(bytes),
            IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture) ?? "",
            _ => value.ToString() ?? ""
        };
    }

    private static void WriteHeader(StreamWriter writer, IReadOnlyList<ColumnMetadata> columns)
    {
        for (int i = 0; i < columns.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(',');
            }

            WriteCsvValue(writer, columns[i].Name);
        }

        writer.WriteLine();
    }

    private static void WriteCsvValue(StreamWriter writer, string value)
    {
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\""));
        writer.Write('"');
    }

    private static string QuoteIdentifier(string identifier)
    {
        return "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static string MakeSafeFileName(string name)
    {
        StringBuilder builder = new();
        foreach (char c in name)
        {
            builder.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
        }

        return builder.Length == 0 ? "unknown" : builder.ToString();
    }
}
