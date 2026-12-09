using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Crowd.Admin.Api.Workers
{
    /// <summary>
    /// Xoa queue cua tinh nang da bo (chay luc khoi dong, lam lai bao nhieu lan cung duoc). Queue khong ai nghe nhung van
    /// gan vao exchange se GOM MAI message — vd admin-svc.audit gan routing key "#" (moi event) cua nhat ky audit da bo o
    /// kien truc 3.56. Loi (RabbitMQ chua len) chi ghi canh bao: lan khoi dong sau xoa tiep.
    /// </summary>
    public static class DonHangDoiCu
    {
        public static readonly IReadOnlyList<string> CacQueue = new string[] { "admin-svc.audit", "admin-svc.audit.dlq" };

        public static async Task ChayAsync(RabbitMqOptions rabbit, ILogger logger, CancellationToken ct)
        {
            if (rabbit == null)
            {
                throw new ArgumentNullException(nameof(rabbit));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            try
            {
                ConnectionFactory f = new ConnectionFactory();
                f.HostName = rabbit.Host;
                f.Port = rabbit.Port;
                f.UserName = rabbit.UserName;
                f.Password = rabbit.Password;
                f.VirtualHost = rabbit.VirtualHost;
                await using (IConnection ketNoi = await f.CreateConnectionAsync("admin-svc.don-queue-cu", ct))
                {
                    foreach (string q in CacQueue)
                    {
                        // Moi queue mot kenh: xoa queue khong ton tai co the dong kenh (tuy phien ban RabbitMQ).
                        await using (IChannel kenh = await ketNoi.CreateChannelAsync(null, ct))
                        {
                            try
                            {
                                uint conLai = await kenh.QueueDeleteAsync(q, false, false, false, ct);
                                logger.LogInformation("Don queue cu {Queue}: da xoa ({SoMessage} message bo di)", q, conLai);
                            }
                            catch (OperationInterruptedException)
                            {
                                // Khong ton tai — da don tu truoc.
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is BrokerUnreachableException || ex is OperationInterruptedException || ex is System.IO.IOException)
            {
                logger.LogWarning(ex, "Don queue cu: chua ket noi duoc RabbitMQ — lan khoi dong sau lam tiep");
            }
        }
    }
}
