namespace Lumira.Web.Data;

/// <summary>The one salon this installation serves: its contact details and booking rules.</summary>
public class Salon
{
    public int Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>The name in Latin letters, set large on the site. Without it the Persian name stands there.</summary>
    public string? LatinName { get; set; }
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string? Instagram { get; set; }

    /// <summary>Mobile number with WhatsApp, as 09xxxxxxxxx.</summary>
    public string? WhatsApp { get; set; }
    public string? MapUrl { get; set; }
    public string? About { get; set; }

    /// <summary>Distance between offered start times, in minutes.</summary>
    public int SlotStepMinutes { get; set; } = 30;
    public int DaysAhead { get; set; } = 30;
    public int MinNoticeMinutes { get; set; } = 120;
    public int CancelNoticeHours { get; set; } = 24;

    /// <summary>When false, online bookings hold their slot but wait for the salon to confirm.</summary>
    public bool AutoConfirm { get; set; }
    public string AdminPasswordHash { get; set; } = "";
}

public class Service
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public long PriceToman { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Specialist> Specialists { get; set; } = [];
}

public class Specialist
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Service> Services { get; set; } = [];
    public List<WorkingHours> Hours { get; set; } = [];
}

/// <summary>One stretch of a weekday. A lunch break is two rows for the same day.</summary>
public class WorkingHours
{
    public int Id { get; set; }
    public int SpecialistId { get; set; }
    public DayOfWeek Day { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

/// <summary>Time nobody can book. Without a specialist it closes the whole salon.</summary>
public class Closure
{
    public int Id { get; set; }
    public int? SpecialistId { get; set; }
    public Specialist? Specialist { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public string? Reason { get; set; }
}

public enum PhotoPlace { Gallery, Hero, Detail, Bride, Team, Room }

/// <summary>A picture on the site. Two files belong to it: {Src}-l.{Ext} and {Src}-s.{Ext}.</summary>
public class Photo
{
    public int Id { get; set; }
    public PhotoPlace Place { get; set; }
    public string Src { get; set; } = "";
    public string Ext { get; set; } = "jpg";
    public int Width { get; set; }
    public int Height { get; set; }
    public string Title { get; set; } = "";
    public int? ServiceId { get; set; }
    public Service? Service { get; set; }
    public int? SpecialistId { get; set; }
    public Specialist? Specialist { get; set; }
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;

    /// <summary>Who took it, when it is not the salon's own. Printed at the foot of the page.</summary>
    public string? Credit { get; set; }
    public string? CreditUrl { get; set; }

    public string Large => $"{Src}-l.{Ext}";
    public string Small => $"{Src}-s.{Ext}";
}

public enum AppointmentStatus { Pending, Confirmed, Done, NoShow, Cancelled }
public enum AppointmentSource { Online, Staff }

/// <summary>Times are the salon's own wall clock (Tehran), because that is what everyone reads.</summary>
public class Appointment
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public int ServiceId { get; set; }
    public Service Service { get; set; } = null!;
    public int SpecialistId { get; set; }
    public Specialist Specialist { get; set; } = null!;
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }

    /// <summary>Price when it was booked, so a later price change does not rewrite history.</summary>
    public long PriceToman { get; set; }
    public AppointmentStatus Status { get; set; }
    public AppointmentSource Source { get; set; }
    public string? CustomerNote { get; set; }
    public string? StaffNote { get; set; }
    public DateTime CreatedAt { get; set; }
}
