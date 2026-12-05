namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Entity: факт сдачи домашней работы студентом по конкретному заданию.
/// </summary>
public sealed class Submission
{
    public Submission(
        string submissionId,
        string studentId,
        string studentName,
        string assignmentId,
        string artifactId,
        string originalFileName,
        int attemptNumber,
        DateTime submittedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(submissionId))
            throw new ArgumentException("ID сдачи не может быть пустым.", nameof(submissionId));
        if (string.IsNullOrWhiteSpace(studentId))
            throw new ArgumentException("ID студента не может быть пустым.", nameof(studentId));
        if (string.IsNullOrWhiteSpace(assignmentId))
            throw new ArgumentException("ID задания не может быть пустым.", nameof(assignmentId));
        if (string.IsNullOrWhiteSpace(artifactId))
            throw new ArgumentException("ID артефакта не может быть пустым.", nameof(artifactId));

        SubmissionId = submissionId.Trim();
        StudentId = studentId.Trim();
        StudentName = string.IsNullOrWhiteSpace(studentName) ? StudentId : studentName.Trim();
        AssignmentId = assignmentId.Trim();
        ArtifactId = artifactId.Trim();
        OriginalFileName = originalFileName;
        AttemptNumber = attemptNumber < 1 ? 1 : attemptNumber;
        SubmittedAtUtc = submittedAtUtc;
    }

    public string SubmissionId { get; }

    public string StudentId { get; }

    public string StudentName { get; }

    public string AssignmentId { get; }

    public string ArtifactId { get; }

    public string OriginalFileName { get; }

    public int AttemptNumber { get; }

    public DateTime SubmittedAtUtc { get; }
}
