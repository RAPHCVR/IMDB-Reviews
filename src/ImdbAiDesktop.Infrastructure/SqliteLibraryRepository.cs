using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Models;
using Microsoft.Data.Sqlite;

namespace ImdbAiDesktop.Infrastructure;

public sealed class SqliteLibraryRepository(ISettingsService settingsService) : ILibraryRepository
{
    private const string SchemaSql = """
        PRAGMA journal_mode = WAL;
        PRAGMA foreign_keys = ON;

        CREATE TABLE IF NOT EXISTS titles (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            original_title TEXT,
            title_type TEXT,
            year INTEGER,
            end_year INTEGER,
            release_date TEXT,
            runtime_minutes INTEGER,
            rating REAL,
            vote_count INTEGER,
            certificate TEXT,
            genres_json TEXT NOT NULL DEFAULT '[]',
            plot TEXT,
            image_url TEXT,
            image_width INTEGER,
            image_height INTEGER,
            image_caption TEXT,
            latest_trailer_id TEXT,
            production_stage TEXT,
            production_stage_id TEXT,
            languages_json TEXT NOT NULL DEFAULT '[]',
            countries_json TEXT NOT NULL DEFAULT '[]',
            raw_json TEXT,
            source_updated_at TEXT NOT NULL,
            details_last_synced_at TEXT,
            reviews_last_synced_at TEXT,
            imdb_review_count INTEGER,
            importable_review_count INTEGER,
            importable_review_count_source_total INTEGER
        );

        CREATE TABLE IF NOT EXISTS reviews (
            id TEXT PRIMARY KEY,
            title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            author_nickname TEXT,
            author_rating REAL,
            helpful_up_votes INTEGER,
            helpful_down_votes INTEGER,
            submission_date TEXT,
            summary TEXT,
            review_text TEXT NOT NULL,
            raw_json TEXT,
            fetched_at TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS idx_reviews_title_id ON reviews(title_id);

        CREATE TABLE IF NOT EXISTS charts (
            chart_name TEXT NOT NULL,
            title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            rank INTEGER NOT NULL,
            fetched_at TEXT NOT NULL,
            PRIMARY KEY (chart_name, title_id)
        );

        CREATE TABLE IF NOT EXISTS lists (
            list_id TEXT PRIMARY KEY,
            name TEXT,
            description TEXT,
            author_username TEXT,
            item_total INTEGER,
            metadata_json TEXT,
            fetched_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS list_items (
            list_id TEXT NOT NULL REFERENCES lists(list_id) ON DELETE CASCADE,
            title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            item_id TEXT,
            absolute_position INTEGER,
            added_at TEXT,
            item_description TEXT,
            fetched_at TEXT NOT NULL,
            PRIMARY KEY (list_id, title_id)
        );

        CREATE TABLE IF NOT EXISTS sync_jobs (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            command TEXT NOT NULL,
            arguments_json TEXT NOT NULL,
            status TEXT NOT NULL,
            started_at TEXT NOT NULL,
            completed_at TEXT,
            message TEXT,
            log_text TEXT,
            error_text TEXT,
            processed_count INTEGER NOT NULL DEFAULT 0,
            exit_code INTEGER
        );

        CREATE TABLE IF NOT EXISTS sync_state (
            key TEXT PRIMARY KEY,
            value TEXT,
            updated_at TEXT NOT NULL
        );

        CREATE VIRTUAL TABLE IF NOT EXISTS title_search USING fts5(title_id UNINDEXED, title, original_title, genres, plot);
        CREATE VIRTUAL TABLE IF NOT EXISTS review_search USING fts5(review_id UNINDEXED, title_id UNINDEXED, summary, review_text);
        """;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SchemaSql;
        await command.ExecuteNonQueryAsync(cancellationToken);
        await EnsureColumnExistsAsync(connection, "titles", "imdb_review_count", "INTEGER", cancellationToken);
        await EnsureColumnExistsAsync(connection, "titles", "importable_review_count", "INTEGER", cancellationToken);
        await EnsureColumnExistsAsync(connection, "titles", "importable_review_count_source_total", "INTEGER", cancellationToken);
    }

    public async Task<DashboardSummary> GetDashboardSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM titles) AS title_count,
                (SELECT COUNT(*) FROM reviews) AS review_count,
                (SELECT COUNT(DISTINCT chart_name) FROM charts) AS chart_count,
                (SELECT COUNT(*) FROM lists) AS list_count;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var titleCount = 0;
        var reviewCount = 0;
        var chartCount = 0;
        var listCount = 0;
        if (await reader.ReadAsync(cancellationToken))
        {
            titleCount = reader.GetInt32(0);
            reviewCount = reader.GetInt32(1);
            chartCount = reader.GetInt32(2);
            listCount = reader.GetInt32(3);
        }

        var recentJobs = await GetRecentJobsAsync(5, cancellationToken);
        return new DashboardSummary(
            TitleCount: titleCount,
            ReviewCount: reviewCount,
            ChartCount: chartCount,
            ListCount: listCount,
            LastSyncJob: recentJobs.FirstOrDefault(),
            RecentJobs: recentJobs);
    }

    public async Task<LibrarySearchResult> SearchLibraryAsync(LibrarySearchQuery query, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var ctes = new List<string>();
        var joins = new List<string>
        {
            """
            LEFT JOIN (
                SELECT title_id, COUNT(*) AS review_count
                FROM reviews
                GROUP BY title_id
            ) review_counts ON review_counts.title_id = t.id
            """,
            """
            LEFT JOIN (
                SELECT title_id, GROUP_CONCAT(chart_name, '|') AS chart_names
                FROM charts
                GROUP BY title_id
            ) chart_names ON chart_names.title_id = t.id
            """,
        };
        var where = new List<string> { "1 = 1" };

        var generalQuery = BuildFtsQuery(query.Query);
        var reviewQuery = BuildFtsQuery(query.ReviewKeyword);
        var rankingParts = new List<string>();

        if (!string.IsNullOrWhiteSpace(generalQuery))
        {
            ctes.Add(
                """
                title_hits AS (
                    SELECT DISTINCT title_id, 0.0 AS title_rank
                    FROM title_search
                    WHERE title_search MATCH $general_query
                )
                """);
            ctes.Add(
                """
                general_review_hits AS (
                    SELECT DISTINCT title_id, 1.0 AS review_rank
                    FROM review_search
                    WHERE review_search MATCH $general_query
                )
                """);
            joins.Add("LEFT JOIN title_hits th ON th.title_id = t.id");
            joins.Add("LEFT JOIN general_review_hits grh ON grh.title_id = t.id");
            where.Add("(th.title_id IS NOT NULL OR grh.title_id IS NOT NULL)");
            rankingParts.Add("COALESCE(th.title_rank, 1000.0)");
            rankingParts.Add("COALESCE(grh.review_rank, 1000.0)");
            command.Parameters.AddWithValue("$general_query", generalQuery);
        }

        if (!string.IsNullOrWhiteSpace(reviewQuery))
        {
            ctes.Add(
                """
                keyword_review_hits AS (
                    SELECT DISTINCT title_id, 0.0 AS review_rank
                    FROM review_search
                    WHERE review_search MATCH $review_query
                )
                """);
            joins.Add("LEFT JOIN keyword_review_hits rkh ON rkh.title_id = t.id");
            where.Add("rkh.title_id IS NOT NULL");
            rankingParts.Add("COALESCE(rkh.review_rank, 1000.0)");
            command.Parameters.AddWithValue("$review_query", reviewQuery);
        }

        if (!string.IsNullOrWhiteSpace(query.TitleType))
        {
            where.Add("t.title_type = $title_type");
            command.Parameters.AddWithValue("$title_type", query.TitleType);
        }

        if (!string.IsNullOrWhiteSpace(query.Genre))
        {
            where.Add("EXISTS (SELECT 1 FROM json_each(t.genres_json) WHERE LOWER(TRIM(CAST(json_each.value AS TEXT))) = LOWER($genre))");
            command.Parameters.AddWithValue("$genre", query.Genre.Trim());
        }

        if (query.MinYear.HasValue)
        {
            where.Add("t.year >= $min_year");
            command.Parameters.AddWithValue("$min_year", query.MinYear.Value);
        }

        if (query.MaxYear.HasValue)
        {
            where.Add("t.year <= $max_year");
            command.Parameters.AddWithValue("$max_year", query.MaxYear.Value);
        }

        if (query.MinRating.HasValue)
        {
            where.Add("t.rating >= $min_rating");
            command.Parameters.AddWithValue("$min_rating", query.MinRating.Value);
        }

        if (query.MaxRating.HasValue)
        {
            where.Add("t.rating <= $max_rating");
            command.Parameters.AddWithValue("$max_rating", query.MaxRating.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Chart))
        {
            where.Add("EXISTS (SELECT 1 FROM charts c WHERE c.title_id = t.id AND c.chart_name = $chart)");
            command.Parameters.AddWithValue("$chart", query.Chart);
        }

        command.Parameters.AddWithValue("$limit", query.Limit);
        command.Parameters.AddWithValue("$offset", query.Offset);

        var sql = new StringBuilder();
        if (ctes.Count > 0)
        {
            sql.Append("WITH ");
            sql.Append(string.Join(", ", ctes));
            sql.AppendLine();
        }

        sql.AppendLine(
            """
            SELECT
                t.id,
                t.title,
                t.original_title,
                t.title_type,
                t.year,
                t.rating,
                t.vote_count,
                COALESCE(review_counts.review_count, 0) AS review_count,
                t.imdb_review_count,
                t.importable_review_count,
                t.importable_review_count_source_total,
                t.genres_json,
                t.plot,
                t.image_url,
                COALESCE(chart_names.chart_names, '') AS chart_names,
                t.details_last_synced_at,
                t.reviews_last_synced_at,
                COUNT(*) OVER() AS total_count
            FROM titles t
            """);
        foreach (var join in joins)
        {
            sql.AppendLine(join);
        }

        sql.Append("WHERE ");
        sql.AppendLine(string.Join(" AND ", where));
        if (rankingParts.Count > 0)
        {
            sql.AppendLine($"ORDER BY {string.Join(" + ", rankingParts)}, CASE WHEN t.rating IS NULL THEN 1 ELSE 0 END, t.rating DESC, COALESCE(review_counts.review_count, 0) DESC, t.title ASC");
        }
        else
        {
            sql.AppendLine("ORDER BY CASE WHEN t.rating IS NULL THEN 1 ELSE 0 END, t.rating DESC, COALESCE(review_counts.review_count, 0) DESC, t.title ASC");
        }

        sql.AppendLine("LIMIT $limit OFFSET $offset;");
        command.CommandText = sql.ToString();

        var results = new List<TitleSummary>();
        var totalCount = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (totalCount == 0)
            {
                totalCount = reader.GetInt32(17);
            }

            results.Add(MapTitleSummary(reader));
        }

        return new LibrarySearchResult(results, totalCount);
    }

    public async Task<TitleDetails?> GetTitleDetailsAsync(string titleId, ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending, string? reviewKeyword = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                t.id,
                t.title,
                t.original_title,
                t.title_type,
                t.year,
                t.rating,
                t.vote_count,
                COALESCE((SELECT COUNT(*) FROM reviews r WHERE r.title_id = t.id), 0) AS review_count,
                t.imdb_review_count,
                t.importable_review_count,
                t.importable_review_count_source_total,
                t.genres_json,
                t.plot,
                t.image_url,
                COALESCE((SELECT GROUP_CONCAT(chart_name, '|') FROM charts c WHERE c.title_id = t.id), '') AS chart_names,
                t.details_last_synced_at,
                t.reviews_last_synced_at,
                t.release_date,
                t.runtime_minutes,
                t.certificate,
                t.production_stage,
                t.latest_trailer_id,
                t.languages_json,
                t.countries_json,
                t.raw_json
            FROM titles t
            WHERE t.id = $title_id;
            """;
        command.Parameters.AddWithValue("$title_id", titleId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var summary = MapTitleSummary(reader);

        var releaseDate = GetNullableString(reader, 17);
        var runtimeMinutes = GetNullableInt(reader, 18);
        var certificate = GetNullableString(reader, 19);
        var productionStage = GetNullableString(reader, 20);
        var latestTrailerId = GetNullableString(reader, 21);
        var languages = ParseJsonArray(GetNullableString(reader, 22));
        var countries = ParseJsonArray(GetNullableString(reader, 23));
        var rawJson = GetNullableString(reader, 24);
        await reader.DisposeAsync();

        var details = new TitleDetails(
            Summary: summary,
            ReleaseDate: releaseDate,
            RuntimeMinutes: runtimeMinutes,
            Certificate: certificate,
            ProductionStage: productionStage,
            LatestTrailerId: latestTrailerId,
            Languages: languages,
            Countries: countries,
            Lists: await GetListMembershipsAsync(connection, titleId, cancellationToken),
            Reviews: await GetReviewsAsync(connection, titleId, reviewSort, reviewKeyword, cancellationToken),
            RawJson: rawJson);

        return details;
    }

    public async Task<IReadOnlyDictionary<string, TitleSummary>> GetTitleSummariesAsync(
        IEnumerable<string> titleIds,
        CancellationToken cancellationToken = default)
    {
        var ids = titleIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<string, TitleSummary>(StringComparer.OrdinalIgnoreCase);
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var parameterNames = new List<string>(ids.Length);
        for (var index = 0; index < ids.Length; index++)
        {
            var parameterName = $"$id_{index}";
            parameterNames.Add(parameterName);
            command.Parameters.AddWithValue(parameterName, ids[index]);
        }

        command.CommandText =
            $"""
            SELECT
                t.id,
                t.title,
                t.original_title,
                t.title_type,
                t.year,
                t.rating,
                t.vote_count,
                COALESCE(review_counts.review_count, 0) AS review_count,
                t.imdb_review_count,
                t.importable_review_count,
                t.importable_review_count_source_total,
                t.genres_json,
                t.plot,
                t.image_url,
                COALESCE(chart_names.chart_names, '') AS chart_names,
                t.details_last_synced_at,
                t.reviews_last_synced_at
            FROM titles t
            LEFT JOIN (
                SELECT title_id, COUNT(*) AS review_count
                FROM reviews
                GROUP BY title_id
            ) review_counts ON review_counts.title_id = t.id
            LEFT JOIN (
                SELECT title_id, GROUP_CONCAT(chart_name, '|') AS chart_names
                FROM charts
                GROUP BY title_id
            ) chart_names ON chart_names.title_id = t.id
            WHERE t.id IN ({string.Join(", ", parameterNames)});
            """;

        var summaries = new Dictionary<string, TitleSummary>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var summary = MapTitleSummary(reader);
            summaries[summary.Id] = summary;
        }

        return summaries;
    }

    public async Task<IReadOnlyList<SyncJobRecord>> GetRecentJobsAsync(int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, command, arguments_json, status, started_at, completed_at, message, log_text, error_text, processed_count, exit_code
            FROM sync_jobs
            ORDER BY id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        return await ReadJobsAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<SyncJobRecord>> GetJobsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, command, arguments_json, status, started_at, completed_at, message, log_text, error_text, processed_count, exit_code
            FROM sync_jobs
            ORDER BY id DESC;
            """;
        return await ReadJobsAsync(command, cancellationToken);
    }

    public async Task<SyncJobRecord?> GetJobAsync(long jobId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, command, arguments_json, status, started_at, completed_at, message, log_text, error_text, processed_count, exit_code
            FROM sync_jobs
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", jobId);
        var jobs = await ReadJobsAsync(command, cancellationToken);
        return jobs.FirstOrDefault();
    }

    public async Task<long> CreateJobAsync(string command, string argumentsJson, string? message = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var sqlCommand = connection.CreateCommand();
        sqlCommand.CommandText = """
            INSERT INTO sync_jobs (command, arguments_json, status, started_at, message, processed_count)
            VALUES ($command, $arguments_json, $status, $started_at, $message, 0);
            SELECT last_insert_rowid();
            """;
        sqlCommand.Parameters.AddWithValue("$command", command);
        sqlCommand.Parameters.AddWithValue("$arguments_json", argumentsJson);
        sqlCommand.Parameters.AddWithValue("$status", SyncJobStatus.Pending.ToString());
        sqlCommand.Parameters.AddWithValue("$started_at", DateTimeOffset.UtcNow.ToString("O"));
        sqlCommand.Parameters.AddWithValue("$message", (object?)message ?? DBNull.Value);
        var scalar = await sqlCommand.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(scalar, CultureInfo.InvariantCulture);
    }

    public async Task UpdateJobAsync(long jobId, SyncJobStatus status, string? message = null, string? errorText = null, int? processedCount = null, int? exitCode = null, bool appendLog = false, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        var setClauses = new List<string> { "status = $status" };
        command.Parameters.AddWithValue("$status", status.ToString());
        command.Parameters.AddWithValue("$id", jobId);

        if (message is not null)
        {
            setClauses.Add("message = $message");
            command.Parameters.AddWithValue("$message", message);
        }

        if (errorText is not null)
        {
            setClauses.Add("error_text = $error_text");
            command.Parameters.AddWithValue("$error_text", errorText);
        }

        if (processedCount.HasValue)
        {
            setClauses.Add("processed_count = $processed_count");
            command.Parameters.AddWithValue("$processed_count", processedCount.Value);
        }

        if (exitCode.HasValue)
        {
            setClauses.Add("exit_code = $exit_code");
            command.Parameters.AddWithValue("$exit_code", exitCode.Value);
        }

        if (status is SyncJobStatus.Succeeded or SyncJobStatus.Failed or SyncJobStatus.Cancelled)
        {
            setClauses.Add("completed_at = $completed_at");
            command.Parameters.AddWithValue("$completed_at", DateTimeOffset.UtcNow.ToString("O"));
        }

        command.CommandText = $"UPDATE sync_jobs SET {string.Join(", ", setClauses)} WHERE id = $id;";
        await command.ExecuteNonQueryAsync(cancellationToken);

        if (appendLog && !string.IsNullOrWhiteSpace(message))
        {
            await AppendJobLogInternalAsync(connection, transaction, jobId, message!, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AppendJobLogAsync(long jobId, string logLine, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await AppendJobLogInternalAsync(connection, transaction, jobId, logLine, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<string>> GetExistingTitleIdsAsync(IEnumerable<string> titleIds, CancellationToken cancellationToken = default)
    {
        var ids = titleIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ids.Length == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var parameterNames = new List<string>(ids.Length);
        for (var index = 0; index < ids.Length; index++)
        {
            var parameterName = $"$id_{index}";
            parameterNames.Add(parameterName);
            command.Parameters.AddWithValue(parameterName, ids[index]);
        }

        command.CommandText = $"SELECT id FROM titles WHERE id IN ({string.Join(", ", parameterNames)});";
        var existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            existingIds.Add(reader.GetString(0));
        }

        return existingIds;
    }

    public async Task<DeleteLocalTitleResult> DeleteTitleLocalDataAsync(
        string titleId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(titleId))
        {
            return new DeleteLocalTitleResult(false, 0, 0, 0);
        }

        var settings = await settingsService.GetAsync(cancellationToken);
        if (!File.Exists(settings.DatabasePath))
        {
            return new DeleteLocalTitleResult(false, 0, 0, 0);
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var existed = await ScalarIntAsync(
            connection,
            transaction,
            "SELECT COUNT(*) FROM titles WHERE id = $title_id;",
            cancellationToken,
            ("$title_id", titleId)) > 0;

        if (!existed)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new DeleteLocalTitleResult(false, 0, 0, 0);
        }

        var deletedReviewCount = await ScalarIntAsync(
            connection,
            transaction,
            "SELECT COUNT(*) FROM reviews WHERE title_id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));
        var deletedChartCount = await ScalarIntAsync(
            connection,
            transaction,
            "SELECT COUNT(*) FROM charts WHERE title_id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));
        var deletedListMembershipCount = await ScalarIntAsync(
            connection,
            transaction,
            "SELECT COUNT(*) FROM list_items WHERE title_id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            "DELETE FROM review_search WHERE title_id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            "DELETE FROM title_search WHERE title_id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            "DELETE FROM sync_state WHERE key LIKE $prefix;",
            cancellationToken,
            ("$prefix", $"reviews:{titleId}:%"));
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            "DELETE FROM titles WHERE id = $title_id;",
            cancellationToken,
            ("$title_id", titleId));
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            DELETE FROM lists
            WHERE NOT EXISTS (
                SELECT 1
                FROM list_items
                WHERE list_items.list_id = lists.list_id
            );
            """,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new DeleteLocalTitleResult(true, deletedReviewCount, deletedChartCount, deletedListMembershipCount);
    }

    public async Task<StorageSnapshot> GetStorageSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        return await GetStorageSnapshotCoreAsync(settings.DatabasePath, cancellationToken);
    }

    public async Task<StorageSnapshot> CompactDatabaseAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        if (!File.Exists(settings.DatabasePath))
        {
            return await GetStorageSnapshotCoreAsync(settings.DatabasePath, cancellationToken);
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using (var optimizeCommand = connection.CreateCommand())
        {
            optimizeCommand.CommandText = "PRAGMA optimize;";
            await optimizeCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var checkpointCommand = connection.CreateCommand())
        {
            checkpointCommand.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            await checkpointCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var vacuumCommand = connection.CreateCommand())
        {
            vacuumCommand.CommandTimeout = 120;
            vacuumCommand.CommandText = "VACUUM;";
            await vacuumCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        return await GetStorageSnapshotCoreAsync(settings.DatabasePath, cancellationToken);
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(settings.DatabasePath)!);
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = settings.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        };

        var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA busy_timeout = 5000;
            PRAGMA synchronous = NORMAL;
            PRAGMA temp_store = MEMORY;
            """;
        await pragmaCommand.ExecuteNonQueryAsync(cancellationToken);
        return connection;
    }

    private async Task<StorageSnapshot> GetStorageSnapshotCoreAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var normalizedPath = Path.GetFullPath(databasePath);
        var databaseExists = File.Exists(normalizedPath);
        var walPath = normalizedPath + "-wal";
        var databaseSizeBytes = databaseExists ? new FileInfo(normalizedPath).Length : 0L;
        var walSizeBytes = File.Exists(walPath) ? new FileInfo(walPath).Length : 0L;

        if (!databaseExists)
        {
            return new StorageSnapshot(
                normalizedPath,
                DatabaseExists: false,
                DatabaseSizeBytes: 0,
                WalSizeBytes: walSizeBytes,
                ReclaimableBytes: 0,
                TitleCount: 0,
                ReviewCount: 0,
                ChartCount: 0,
                ListCount: 0,
                JournalMode: "missing");
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        var pageSize = await ScalarLongAsync(connection, null, "PRAGMA page_size;", cancellationToken);
        var freelistCount = await ScalarLongAsync(connection, null, "PRAGMA freelist_count;", cancellationToken);
        var journalMode = await ScalarStringAsync(connection, null, "PRAGMA journal_mode;", cancellationToken) ?? "unknown";
        await using var countsCommand = connection.CreateCommand();
        countsCommand.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM titles) AS title_count,
                (SELECT COUNT(*) FROM reviews) AS review_count,
                (SELECT COUNT(DISTINCT chart_name) FROM charts) AS chart_count,
                (SELECT COUNT(*) FROM lists) AS list_count;
            """;

        var titleCount = 0;
        var reviewCount = 0;
        var chartCount = 0;
        var listCount = 0;
        await using (var reader = await countsCommand.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                titleCount = reader.GetInt32(0);
                reviewCount = reader.GetInt32(1);
                chartCount = reader.GetInt32(2);
                listCount = reader.GetInt32(3);
            }
        }

        return new StorageSnapshot(
            normalizedPath,
            DatabaseExists: true,
            DatabaseSizeBytes: databaseSizeBytes,
            WalSizeBytes: walSizeBytes,
            ReclaimableBytes: pageSize * freelistCount,
            TitleCount: titleCount,
            ReviewCount: reviewCount,
            ChartCount: chartCount,
            ListCount: listCount,
            JournalMode: journalMode);
    }

    private static async Task<IReadOnlyList<ListMembership>> GetListMembershipsAsync(
        SqliteConnection connection,
        string titleId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT li.list_id, l.name, li.absolute_position
            FROM list_items li
            LEFT JOIN lists l ON l.list_id = li.list_id
            WHERE li.title_id = $title_id
            ORDER BY li.absolute_position ASC;
            """;
        command.Parameters.AddWithValue("$title_id", titleId);

        var items = new List<ListMembership>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(
                new ListMembership(
                    ListId: reader.GetString(0),
                    Name: GetNullableString(reader, 1),
                    AbsolutePosition: GetNullableInt(reader, 2)));
        }

        return items;
    }

    private static async Task<IReadOnlyList<ReviewSummary>> GetReviewsAsync(
        SqliteConnection connection,
        string titleId,
        ReviewSortOption reviewSort,
        string? reviewKeyword,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        var reviewQuery = BuildFtsQuery(reviewKeyword);
        var sql = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(reviewQuery))
        {
            sql.AppendLine(
                """
                WITH keyword_hits AS (
                    SELECT review_id
                    FROM review_search
                    WHERE review_search MATCH $review_query
                )
                """);
            command.Parameters.AddWithValue("$review_query", reviewQuery);
        }

        sql.AppendLine(
            """
            SELECT r.id, r.title_id, r.author_nickname, r.author_rating, r.helpful_up_votes, r.helpful_down_votes, r.submission_date, r.summary, r.review_text
            FROM reviews r
            """);
        if (!string.IsNullOrWhiteSpace(reviewQuery))
        {
            sql.AppendLine("INNER JOIN keyword_hits kh ON kh.review_id = r.id");
        }

        sql.AppendLine("WHERE r.title_id = $title_id");
        sql.AppendLine(reviewSort switch
        {
            ReviewSortOption.SubmissionDateDescending =>
                "ORDER BY r.submission_date DESC, COALESCE(r.helpful_up_votes, 0) DESC",
            ReviewSortOption.AuthorRatingDescending =>
                "ORDER BY COALESCE(r.author_rating, -1) DESC, COALESCE(r.helpful_up_votes, 0) DESC, r.submission_date DESC",
            ReviewSortOption.AuthorRatingAscending =>
                "ORDER BY COALESCE(r.author_rating, 11) ASC, COALESCE(r.helpful_up_votes, 0) DESC, r.submission_date DESC",
            _ =>
                "ORDER BY COALESCE(r.helpful_up_votes, 0) DESC, COALESCE(r.helpful_down_votes, 0) ASC, r.submission_date DESC",
        });
        sql.AppendLine(";");
        command.CommandText = sql.ToString();
        command.Parameters.AddWithValue("$title_id", titleId);

        var reviews = new List<ReviewSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            reviews.Add(
                new ReviewSummary(
                    Id: reader.GetString(0),
                    TitleId: reader.GetString(1),
                    AuthorNickname: GetNullableString(reader, 2),
                    AuthorRating: GetNullableDouble(reader, 3),
                    HelpfulUpVotes: GetNullableInt(reader, 4),
                    HelpfulDownVotes: GetNullableInt(reader, 5),
                    SubmissionDate: ParseDateOnly(GetNullableString(reader, 6)),
                    Summary: GetNullableString(reader, 7),
                    ReviewText: reader.GetString(8)));
        }

        return reviews;
    }

    private static async Task<IReadOnlyList<SyncJobRecord>> ReadJobsAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        var jobs = new List<SyncJobRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            jobs.Add(MapSyncJob(reader));
        }

        return jobs;
    }

    private static SyncJobRecord MapSyncJob(SqliteDataReader reader)
    {
        return new SyncJobRecord(
            Id: reader.GetInt64(0),
            Command: reader.GetString(1),
            ArgumentsJson: reader.GetString(2),
            Status: Enum.TryParse<SyncJobStatus>(reader.GetString(3), out var status) ? status : SyncJobStatus.Pending,
            StartedAt: ParseDateTimeOffset(reader.GetString(4)) ?? DateTimeOffset.UtcNow,
            CompletedAt: ParseDateTimeOffset(GetNullableString(reader, 5)),
            Message: GetNullableString(reader, 6),
            LogText: GetNullableString(reader, 7),
            ErrorText: GetNullableString(reader, 8),
            ProcessedCount: reader.IsDBNull(9) ? 0 : reader.GetInt32(9),
            ExitCode: GetNullableInt(reader, 10));
    }

    private static async Task AppendJobLogInternalAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long jobId,
        string logLine,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE sync_jobs
            SET log_text = CASE
                WHEN log_text IS NULL OR log_text = '' THEN $log_line
                ELSE log_text || char(10) || $log_line
            END
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", jobId);
        command.Parameters.AddWithValue("$log_line", logLine);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<int> ScalarIntAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        var value = await ScalarLongAsync(connection, transaction, sql, cancellationToken, parameters);
        return (int)value;
    }

    private static async Task<long> ScalarLongAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var scalar = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task<string?> ScalarStringAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var scalar = await command.ExecuteScalarAsync(cancellationToken);
        return scalar?.ToString();
    }

    private static string? GetNullableString(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    private static int? GetNullableInt(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    private static double? GetNullableDouble(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetDouble(ordinal);
    private static DateTimeOffset? ParseDateTimeOffset(string? value) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
    private static DateOnly? ParseDateOnly(string? value) => DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
    private static IReadOnlyList<string> ParsePipeSeparated(string? value) => string.IsNullOrWhiteSpace(value) ? Array.Empty<string>() : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private static IReadOnlyList<string> ParseJsonArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<string>();
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private static string? BuildFtsQuery(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var tokens = Regex.Matches(value, "[\\p{L}\\p{N}]+").Select(match => $"{match.Value}*").Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
        return tokens.Length == 0 ? null : string.Join(" AND ", tokens);
    }

    private static TitleSummary MapTitleSummary(SqliteDataReader reader, int startIndex = 0)
    {
        var imdbReviewCount = GetNullableInt(reader, startIndex + 8);
        var importableReviewCount = GetValidatedImportableReviewCount(
            GetNullableInt(reader, startIndex + 9),
            GetNullableInt(reader, startIndex + 10),
            imdbReviewCount);

        return new TitleSummary(
            Id: reader.GetString(startIndex + 0),
            Title: reader.GetString(startIndex + 1),
            OriginalTitle: GetNullableString(reader, startIndex + 2),
            TitleType: GetNullableString(reader, startIndex + 3),
            Year: GetNullableInt(reader, startIndex + 4),
            Rating: GetNullableDouble(reader, startIndex + 5),
            VoteCount: GetNullableInt(reader, startIndex + 6),
            ReviewCount: reader.GetInt32(startIndex + 7),
            ImdbReviewCount: imdbReviewCount,
            Genres: ParseJsonArray(GetNullableString(reader, startIndex + 11)),
            Plot: GetNullableString(reader, startIndex + 12),
            ImageUrl: GetNullableString(reader, startIndex + 13),
            Charts: ParsePipeSeparated(GetNullableString(reader, startIndex + 14)),
            DetailsLastSyncedAt: ParseDateTimeOffset(GetNullableString(reader, startIndex + 15)),
            ReviewsLastSyncedAt: ParseDateTimeOffset(GetNullableString(reader, startIndex + 16)),
            ImportableReviewCount: importableReviewCount);
    }

    private static int? GetValidatedImportableReviewCount(
        int? importableReviewCount,
        int? importableReviewCountSourceTotal,
        int? imdbReviewCount)
    {
        if (importableReviewCount is null || importableReviewCount < 0)
        {
            return null;
        }

        if (imdbReviewCount == importableReviewCountSourceTotal)
        {
            return importableReviewCount;
        }

        return !imdbReviewCount.HasValue && !importableReviewCountSourceTotal.HasValue
            ? importableReviewCount
            : null;
    }

    private static async Task EnsureColumnExistsAsync(
        SqliteConnection connection,
        string tableName,
        string columnName,
        string columnDefinition,
        CancellationToken cancellationToken)
    {
        await using var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = $"PRAGMA table_info({tableName});";
        await using var reader = await pragmaCommand.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        await reader.DisposeAsync();
        await using var alterCommand = connection.CreateCommand();
        alterCommand.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
        await alterCommand.ExecuteNonQueryAsync(cancellationToken);
    }
}
