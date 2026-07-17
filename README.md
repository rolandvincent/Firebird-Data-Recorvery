# FirebirdDbRecorver

Tool command-line untuk membantu membaca dan mengekstrak data dari database Firebird yang rusak. Fokus utamanya adalah recovery best-effort: membaca page database yang masih bisa dibaca, mengambil string/record yang masih utuh, lalu menulis hasilnya ke CSV.

## Project

Source aplikasi ada di folder:

```text
FirebirdDbViewer/
```

Project utama:

```text
FirebirdDbViewer/FirebirdDbRecorver.csproj
```

## Build

```powershell
cd D:\Github\WinFormUI\FirebirdDbRecorver\FirebirdDbViewer
dotnet build
```

## Pemakaian Dasar

```powershell
dotnet run -- D:\FDB\data_new.gdb D:\FDB\recovery_output --page-size 4096
```

Output utama:

- `page_report.csv` - daftar page yang terbaca, tipe page, relation id, dan jumlah string.
- `recovered_strings.txt` - string ASCII/UTF-16 yang ditemukan dari page database.
- `tables\*.csv` - hasil record yang berhasil dipulihkan per relation/table.
- `relation_summary.csv` - ringkasan relation id, nama tabel, status metadata, dan jumlah data page.
- `metadata_tables.csv` - metadata tabel yang berhasil dimuat.
- `schema_columns.csv` - metadata kolom yang berhasil dimuat.

## Metadata Tabel dan Kolom

Jika metadata tidak diberikan, tool mencoba beberapa jalur secara berurutan:

1. Membaca metadata dari database target lewat engine Firebird.
2. Jika gagal/kosong, mencari sibling schema seperti `data_old.gdb` di folder yang sama.
3. Jika tidak ada schema sibling, membaca metadata langsung dari raw page system table yang masih utuh.

Raw-page metadata membaca system table Firebird berikut:

- `RDB$RELATIONS` untuk nama tabel dan relation id.
- `RDB$RELATION_FIELDS` untuk nama kolom dan urutan kolom.

Mode raw-page bersifat best-effort. Nama tabel/kolom yang masih utuh bisa dipakai, tetapi tipe kolom biasanya masih `UNKNOWN` karena tidak selalu semua metadata system table selamat.

## Contoh dengan Schema Lama

Jika ada database lama yang masih sehat, gunakan sebagai sumber metadata:

```powershell
dotnet run -- D:\FDB\data_new.gdb D:\FDB\recovery_output --schema-db D:\FDB\data_old.gdb --schema-isql "C:\Program Files (x86)\Firebird\Firebird_2_5\bin\isql.exe" --page-size 4096
```

Ini biasanya menghasilkan metadata paling lengkap karena nama tabel, nama kolom, dan tipe kolom dibaca dari database yang masih sehat.

## Paksa Raw Metadata Saja

Untuk menguji recovery metadata dari database rusak tanpa memakai `data_old.gdb`:

```powershell
dotnet run -- D:\FDB\data_new.gdb D:\FDB\recovery_raw_only --page-size 4096 --no-schema-sibling
```

## Opsi Penting

- `--page-size N` - paksa page size Firebird, misalnya `1024`, `2048`, `4096`, `8192`, `16384`, atau `32768`.
- `--min-string N` - panjang minimum string yang diekstrak. Default `4`.
- `--all-pages` - ekstrak string dari semua page, bukan hanya data page.
- `--metadata-csv file` - gunakan metadata CSV manual.
- `--schema-db file` - gunakan database lain sebagai sumber schema.
- `--schema-isql file` - gunakan `isql.exe` untuk membaca schema, berguna saat client Firebird berbeda bitness.
- `--schema-client file` - gunakan `fbclient.dll` tertentu.
- `--relation-map-csv file` - map relation id corrupt ke nama tabel tertentu.
- `--include-unknown-rows` - tulis juga row yang tidak punya string/decoded value.
- `--no-schema-sibling` - jangan otomatis memakai sibling schema seperti `data_old.gdb`.

## Format Metadata CSV

```csv
relation_id,table_name,column_name,ordinal_position
129,ABC,KODE,0
129,ABC,ID,1
129,ABC,NAMA_AKTIVITAS,2
```

## Catatan Recovery

Tool ini tidak memperbaiki database Firebird secara in-place. Tool membaca file database sebagai byte/page dan menyimpan hasil yang masih bisa dipulihkan ke file output.

Beberapa `UNKNOWN_RELATION_*` tetap normal, terutama untuk system/internal relation atau relation yang metadata-nya sudah hilang. Jika ada database sehat dengan schema yang sama, gunakan `--schema-db` agar hasil CSV lebih lengkap dan nama tabel lebih akurat.
