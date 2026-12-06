namespace AnewHr.Domain.Recruiting;

/// <summary>How a CV reached the product (spec 0015, Clarify, Import later): HR's upload today; an import from an ATS later (backlog B-95).</summary>
public enum CvArrival
{
    Upload,
    Import,
}
