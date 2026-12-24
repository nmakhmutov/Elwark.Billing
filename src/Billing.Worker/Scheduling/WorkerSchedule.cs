using Microsoft.Extensions.Options;
using Quartz;

namespace Billing.Worker.Scheduling;

internal static class WorkerSchedule
{
    extension(IQuartzBuilder quartz)
    {
        internal void ScheduleEvery<TJob>(Func<WorkerOptions, TimeSpan> interval) where TJob : class, IJob =>
            quartz.ScheduleJob<TJob>(
                (provider, trigger) => trigger
                    .WithIdentity($"{typeof(TJob).Name}Trigger")
                    .StartNow()
                    .WithSimpleSchedule(schedule => schedule
                        .WithInterval(interval(provider.GetRequiredService<IOptions<WorkerOptions>>().Value))
                        .RepeatForever()
                        .WithMisfireInstruction(SimpleTriggerMisfireInstruction.NextWithRemainingCount)
                    ),
                (_, job) => job.WithIdentity(typeof(TJob).Name)
            );
    }
}
