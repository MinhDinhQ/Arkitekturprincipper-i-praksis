using System.Diagnostics;
using Indexing;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace IndexWorker;

/// <summary>
/// Henter mails fra køen én ad gangen og indekserer dem. Start flere workers for at
/// indeksere hurtigere (X-skalering) - køen fordeler beskederne, så hver mail kun
/// behandles af én worker.
///
/// Garantier (S3):
/// - En mail bekræftes (ack) først, når den er gemt. Dør workeren inden, sender
///   RabbitMQ beskeden til en anden worker.
/// - En mail, der fejler, prøves igen. Efter <see cref="MaxAttempts"/> forsøg markeres
///   den som "fejlet" i statuslisten og flyttes til fejl-køen, så den ikke blokerer.
/// </summary>
public class IndexingService(CatalogStore catalog, ShardSet shards, WorkerMetrics metrics, WorkerInfo info,
    ILogger<IndexingService> log)
    : BackgroundService
{
    public const int MaxAttempts = 3;

    private long _indexed, _skipped, _failed;
    private readonly Stopwatch _uptime = Stopwatch.StartNew();
    private TimeSpan _lastReport;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        catalog.EnsureSchema();
        foreach (var shard in shards.All) shard.EnsureSchema();
        log.LogInformation("Worker {Worker} skriver til {Count} shards: {Shards}", info.Name, shards.All.Count,
            string.Join(", ", shards.All.Select(s => s.Shard.Name)));

        await using var connection = await ConnectWithRetryAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await Queue.DeclareAsync(channel);

        // Højst 10 ubehandlede beskeder ad gangen pr. worker, så arbejdet fordeles jævnt
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, ea) => HandleAsync(channel, ea);
        await channel.BasicConsumeAsync(Settings.IndexQueue, autoAck: false, consumer, stoppingToken);

        log.LogInformation("Worker {Worker} lytter på køen {Queue}", info.Name, Settings.IndexQueue);
        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) { }
        log.LogInformation("Worker {Worker} stopper: {Indexed} indekseret, {Failed} fejlede forsøg", info.Name, _indexed, _failed);
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs ea)
    {
        string? path = null;
        var watch = Stopwatch.StartNew();
        try
        {
            path = IndexFileMessage.FromBytes(ea.Body).Path;
            var mail = WordExtractor.Extract(path);

            // Z-skalering: personen afgør, hvilken shard mailen gemmes i (slås op i kataloget)
            var shardName = catalog.ShardFor(mail.Person, shards.Definitions);
            var isNew = shards[shardName].IndexDocument(path, mail.Words, File.GetCreationTime(path), mail.Person);

            // Derefter statuslisten. Crasher workeren imellem, gentages beskeden: mailen springes
            // over i shard'en (findes allerede), og statuslisten opdateres - ingen dubletter.
            var lag = catalog.MarkIndexed(path, mail.Person, shardName);
            var result = new IndexResult(isNew, lag, shardName);

            metrics.Indexed(result, watch.Elapsed);
            if (result.IsNew) Interlocked.Increment(ref _indexed); else Interlocked.Increment(ref _skipped);

            // Bekræft først NU, hvor mailen er gemt både i shard'en og i statuslisten.
            // Fejler bekræftelsen (fx fordi workeren lukkes ned), er mailen stadig indekseret korrekt:
            // RabbitMQ sender den bare til en anden worker, som springer den over. Ikke en fejl.
            try { await channel.BasicAckAsync(ea.DeliveryTag, multiple: false); }
            catch (Exception ackError)
            {
                log.LogInformation("Kunne ikke bekræfte {Path} ({Error}) - den sendes igen og springes over", path, ackError.Message);
            }
        }
        catch (Exception e) when (!channel.IsOpen)
        {
            // Workeren er ved at lukke ned: mailen er ikke bekræftet og sendes til en anden worker
            log.LogInformation("Worker lukker ned - {Path} overtages af en anden worker ({Error})", path, e.Message);
        }
        catch (Exception e)
        {
            Interlocked.Increment(ref _failed);
            bool final;
            try
            {
                // Ulæselig besked: ingen sti at registrere - send den direkte til fejl-køen
                final = path is null || catalog.RecordFailure(path, e.Message, MaxAttempts);
            }
            catch (Exception dbError)
            {
                // Kan statuslisten ikke opdateres (fx database nede), prøves mailen igen senere
                log.LogError("Kunne ikke registrere fejl for {Path}: {Error}", path, dbError.Message);
                final = false;
            }

            metrics.Failed(final);
            if (final)
                log.LogWarning("FEJLET efter {Max} forsøg - flyttet til fejl-køen: {Path} ({Error})", MaxAttempts, path, e.Message);
            else
                log.LogWarning("Forsøg mislykkedes - prøver igen: {Path} ({Error})", path, e.Message);

            // requeue: true = prøv igen. requeue: false = RabbitMQ flytter den til fejl-køen.
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: !final);
        }

        ReportProgress();
    }

    private void ReportProgress()
    {
        if (_uptime.Elapsed - _lastReport < TimeSpan.FromSeconds(5)) return;
        _lastReport = _uptime.Elapsed;
        log.LogInformation("{Worker}: {Indexed} indekseret · {Rate:F0} mails/s · {Skipped} sprunget over · {Failed} fejl",
            info.Name, _indexed, _indexed / _uptime.Elapsed.TotalSeconds, _skipped, _failed);
    }

    private async Task<IConnection> ConnectWithRetryAsync(CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await Queue.ConnectAsync(info.Name); }
            catch (Exception e) when (attempt < 30 && !ct.IsCancellationRequested)
            {
                log.LogWarning("RabbitMQ svarer ikke ({Error}) - prøver igen om 2 s", e.Message);
                await Task.Delay(2000, ct);
            }
        }
    }
}
