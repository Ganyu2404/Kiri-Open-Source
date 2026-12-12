// Makes sure helper programs close when this program closes.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Turnabout.Core;

internal static class KillWithApp
{
	private struct BasicLimit
	{
		public long PerProcessUserTimeLimit;

		public long PerJobUserTimeLimit;

		public uint LimitFlags;

		public nuint MinimumWorkingSetSize;

		public nuint MaximumWorkingSetSize;

		public uint ActiveProcessLimit;

		public nuint Affinity;

		public uint PriorityClass;

		public uint SchedulingClass;
	}

	private struct IoCounters
	{
		public ulong a;

		public ulong b;

		public ulong c;

		public ulong d;

		public ulong e;

		public ulong f;
	}

	private struct ExtendedLimit
	{
		public BasicLimit Basic;

		public IoCounters Io;

		public nuint ProcessMemoryLimit;

		public nuint JobMemoryLimit;

		public nuint PeakProcessMemoryUsed;

		public nuint PeakJobMemoryUsed;
	}

	private static readonly Lazy<nint> Job = new Lazy<nint>(() =>
	{
		nint num = CreateJobObject(IntPtr.Zero, null);
		ExtendedLimit info = new ExtendedLimit
		{
			Basic = new BasicLimit
			{
				LimitFlags = 8192u
			}
		};
		SetInformationJobObject(num, 9, ref info, (uint)Marshal.SizeOf<ExtendedLimit>());
		return num;
	});

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern nint CreateJobObject(nint a, string? name);

	[DllImport("kernel32.dll")]
	private static extern bool SetInformationJobObject(nint job, int cls, ref ExtendedLimit info, uint len);

	[DllImport("kernel32.dll")]
	private static extern bool AssignProcessToJobObject(nint job, nint process);

	public static void Add(Process p)
	{
		try
		{
			if (OperatingSystem.IsWindows())
			{
				AssignProcessToJobObject(Job.Value, p.Handle);
			}
		}
		catch
		{
		}
	}
}
