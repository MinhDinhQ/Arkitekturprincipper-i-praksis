using RabbitMQ.Client;

namespace Indexing;

/// <summary>Opretter forbindelse til RabbitMQ og sikrer, at køerne findes.</summary>
public static class Queue
{
    /// <summary>Mails, der har fejlet alle forsøg, ender her (dead-letter queue).</summary>
    public const string FailedQueue = Settings.IndexQueue + ".fejlet";

    public static async Task<IConnection> ConnectAsync(string clientName)
    {
        var factory = new ConnectionFactory
        {
            HostName = Settings.RabbitHost,
            Port = Settings.RabbitPort,
            UserName = Settings.RabbitUser,
            Password = Settings.RabbitPassword,
        };
        return await factory.CreateConnectionAsync(clientName);
    }

    /// <summary>
    /// Begge køer er "durable": de og deres beskeder overlever en genstart af RabbitMQ.
    /// Afvises en besked uden genforsøg (nack, requeue: false), flytter RabbitMQ den
    /// automatisk til fejl-køen.
    /// </summary>
    public static async Task DeclareAsync(IChannel channel)
    {
        await channel.QueueDeclareAsync(FailedQueue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueDeclareAsync(Settings.IndexQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = FailedQueue,
            });
    }
}
