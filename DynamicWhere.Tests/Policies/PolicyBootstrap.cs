using DynamicWhere.ex.Policies.Config;

namespace DynamicWhere.Tests.Policies
{
    /// <summary>
    /// The one posture this test assembly configures, whichever suite asks for it first.
    /// </summary>
    /// <remarks>
    /// <c>DwPolicy</c> is process-wide, so a suite that configures a posture of its own decides what
    /// every other suite in the run sees. Since 3.3.0 a second call asking for the same posture is a
    /// no-op, which is what lets several suites call this without a lock — but only while they all
    /// ask for the <i>same</i> posture, which is what this type is for.
    /// <para>
    /// The demo API's <c>Employee</c> is exposed by name rather than by reference: the floor leg
    /// drops the API project along with the rest of the EF Core 8 graph, and the endpoint suites
    /// that need the type are dropped with it.
    /// </para>
    /// </remarks>
    internal static class PolicyBootstrap
    {
        /// <summary>The name the endpoint suites address <c>Staff</c> by.</summary>
        internal const string StaffName = "staff";

        /// <summary>The name the 3.5.0 endpoint suite addresses <c>EpCardRow</c> by.</summary>
        internal const string CardRowName = "card-row";

        /// <summary>The name the 3.5.0 endpoint suite addresses <c>EpQueueRow</c> by.</summary>
        internal const string QueueRowName = "queue-row";

        /// <summary>The name the join endpoint suite addresses <c>EpJoinInvoice</c> by.</summary>
        internal const string JoinInvoiceName = "join-invoice";

        /// <summary>The name the join endpoint suite addresses <c>EpJoinUpload</c> by.</summary>
        internal const string JoinUploadName = "join-upload";

        /// <summary>The name the 3.8.0 endpoint suite addresses <c>EpLookupRow</c> by.</summary>
        internal const string LookupRowName = "lookup-row";

        /// <summary>Configures the posture, or confirms the one already in force is it.</summary>
        /// <remarks>
        /// <c>RequireFrom</c> is set so that the process holds a posture an unguarded dictionary call would
        /// trip over if it read one: with it in force, a request with no <c>From</c> on a one-entry dictionary
        /// runs unguarded and is refused guarded, and <c>FromHardeningTests</c> asserts both. Every guarded
        /// dictionary call in this assembly either names its source or passes options of its own.
        /// </remarks>
        internal static void Ensure()
        {
            DwPolicyOptions options = new() { RequireFrom = true };

            options.Entities
                .Expose<Staff>(StaffName)
                .Expose<Person>()
                .Expose<EpCardRow>(CardRowName)
                .Expose<EpQueueRow>(QueueRowName)
                .Expose<EpJoinInvoice>(JoinInvoiceName)
                .Expose<EpJoinUpload>(JoinUploadName)
                .Expose<EpLookupRow>(LookupRowName);

            if (Type.GetType("DynamicWhere.API.Models.Employee, DynamicWhere.API") is { } employee)
            {
                options.Entities.Expose(employee, "Employee");
            }

            if (Type.GetType("DynamicWhere.API.Models.EmployeeDirectoryRow, DynamicWhere.API") is { } directory)
            {
                options.Entities.Expose(directory, "EmployeeDirectory");
            }

            DwPolicy.Configure(options);
        }
    }
}
