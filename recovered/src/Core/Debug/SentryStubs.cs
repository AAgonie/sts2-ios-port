using System;
using System.Collections.Generic;

namespace Sentry
{
	public enum BreadcrumbLevel
	{
		Debug,
		Info,
		Warning,
		Error,
		Critical
	}

	public enum SentryLevel
	{
		Debug,
		Info,
		Warning,
		Error,
		Fatal
	}

	public class Scope
	{
		public void SetTag(string key, string value) { }
		public void SetExtra(string key, object? value) { }
		public void SetFingerprint(params string[] fingerprint) { }
		public void SetFingerprint(IEnumerable<string> fingerprint) { }
		public void AddAttachment(byte[] data, string fileName) { }
		public void SetContext(string key, object value) { }
	}
}

namespace Sentry.Godot
{
	public static class SentrySdk
	{
		public static bool IsEnabled => false;
		public static void CaptureMessage(string message) { }
		public static void CaptureMessage(string message, SentryLevel level) { }
	}
}
