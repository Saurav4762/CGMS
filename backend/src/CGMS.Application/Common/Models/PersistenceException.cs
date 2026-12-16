namespace CGMS.Application.Common.Models;

public enum PersistenceError
{
    ConcurrentWrite,
    SerializationConflict,
    Duplicate,
    MissingReference
}

public enum PersistenceConstraint
{
    Other,
    DepartmentName,
    UserDepartment,
    UserEmail,
    UniversityIdentity,
    UserRole,
    ObligationDepartment,
    EvidenceReview,
    GrievanceReference,
    GrievanceCategoryName,
    GrievanceSubmission,
    GrievanceDepartment,
    OutcomeReview,
    OutcomePublication
}

public sealed class PersistenceException(PersistenceError error, PersistenceConstraint constraint, Exception inner)
    : Exception("The persistence operation could not be completed.", inner)
{
    public PersistenceError Error { get; } = error;
    public PersistenceConstraint Constraint { get; } = constraint;
}
