using ClosedXML.Excel;
using Dapper;
using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.Drawing;
using LmsLinq.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RepoDb;
using System.Diagnostics;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .Build();

string connectionString = configuration.GetConnectionString("DefaultConnection")!;

GlobalConfiguration
    .Setup()
    .UseSqlServer();

using var connection = new SqlConnection(connectionString);

await connection.OpenAsync();

#region D01

string departmentCode = "CS";
string title = "data";
decimal? minCreditHours = 3;

async Task SearchCourses(int pageNumber, string? departmentCode, string? title, decimal? minCreditHours)
{
    string catalogQuery = @"
                       SELECT 
                             c.Code,
                             c.Title,
                             c.CreditHours,
                             d.Name AS DepartmentName
                       FROM academic.Courses AS c
                       JOIN academic.Departments AS d
                            ON c.DepartmentId = d.Id
                            WHERE 1 = 1";

    var parameters = new DynamicParameters();

    if (!string.IsNullOrWhiteSpace(departmentCode))
    {
        catalogQuery += " AND d.Code = @DepartmentCode";
        parameters.Add("DepartmentCode", departmentCode);
    }

    if (!string.IsNullOrWhiteSpace(title))
    {
        catalogQuery += " AND c.Title LIKE @Title";
        parameters.Add("Title", $"%{title}%");
    }

    if (minCreditHours.HasValue)
    {
        catalogQuery += " AND c.CreditHours >= @MinCreditHours";
        parameters.Add("MinCreditHours", minCreditHours);
    }

    catalogQuery += @"
                    ORDER BY c.Title
                    OFFSET @Offset ROWS
                    FETCH NEXT 10 ROWS ONLY";

    parameters.Add("Offset", (pageNumber - 1) * 10);

    var courses = await connection.QueryAsync<CourseRow>(catalogQuery, parameters);

    foreach (var course in courses)
    {
        Console.WriteLine(
            $"{course.Code} | {course.Title} | {course.CreditHours} | {course.DepartmentName}"
        );
    }
}

await SearchCourses(1, departmentCode, title, minCreditHours);

Console.WriteLine("----- Page 2 -----");

await SearchCourses(2, null, null, null);

public record CourseRow(string Code, string Title, decimal CreditHours, string DepartmentName);

#endregion

#region D02
// I Used QuerySingleOrDefaultAsync beceause email should be identifed for onr user
// QuerySingleOrDefaultAsync throws exception if more than one user found
// but Single --> if it finds more than user it returns the first user find.
async Task FindUserByEmail(string email)
{


    string loginQuery = @"SELECT Id , FirstName , Status
                              FROM [identity].[Users]
                              WHERE Email = @Email";

    var parameter = new DynamicParameters();
    parameter.Add("Email", email);

    var user = await connection.QuerySingleOrDefaultAsync<LoginUser>(loginQuery, parameter);

    if (user is not null)
    {
        Console.WriteLine($"welcome {user.FirstName}");
    }
    else
    {
        Console.WriteLine("wrong email or password");
    }



}

await FindUserByEmail("sara.phillips.016@faculty.northbridge.edu");

await FindUserByEmail("ghost@simulation.academy");

record LoginUser(long Id, string FirstName, byte Status);
#endregion

#region D03
async Task ManageCourse()
{
    string CheckCourse = @"SELECT Id
                           FROM academic.Courses
                           WHERE Code = @Code";

    var parameter = new DynamicParameters();
    parameter.Add("Code", "CS999");

    int? courseId = await connection.QueryFirstOrDefaultAsync<int?>(CheckCourse, parameter);

    if (courseId is not null)
    {
        Console.WriteLine($"CS999 already exists (Id {courseId})");
    }
    else
    {
        string department = @"SELECT Id
                                   FROM academic.Departments
                                   WHERE Code = @DepartmentCode";

        int departmentId = await connection.QuerySingleAsync<int>(department, new { DepartmentCode = "CS" });
        string createCourse = @"INSERT INTO academic.Courses
                                  (DepartmentId, Code, Title, CreditHours)
                                OUTPUT INSERTED.Id
                                VALUES (@DepartmentId, @Code, @Title, @CreditHours)";

        int newCourseId = await connection.ExecuteScalarAsync<int>(createCourse, new
        {
            DepartmentId = departmentId,
            Code = "CS999",
            Title = "Cloud Security",
            CreditHours = 3
        });

        courseId = newCourseId;
        Console.WriteLine($"CS999 created, Id {newCourseId}");

    }

    string updateCourse = @"UPDATE academic.Courses
                            SET
                                   Title = @Title ,
                                   CreditHours = @CreditHours
                            WHERE Id = @Id
                            AND (Title <> @Title OR CreditHours <> @CreditHours)";

    var updatedRows = await connection.ExecuteAsync(updateCourse, new
    {
        Id = courseId,
        Title = "Cloud Security Engineering",
        CreditHours = 4
    });

    Console.WriteLine($"{updatedRows} rows updated");

    var vertifyCourse = @"SELECT Code , Title , CreditHours
                          FROM academic.Courses
                          WHERE Id = @Id";

    var course = await connection.QuerySingleAsync<CourseRow>(vertifyCourse, new { Id = courseId });


    Console.WriteLine($"{course.Code} | {course.Title} | {course.CreditHours} h");
}

await ManageCourse();

Console.WriteLine("----------------------");

await ManageCourse();
record CourseRow(string Code, string Title, decimal CreditHours);
#endregion

#region D04
async Task GetDashboard()
{
    string dashBoard = @" SELECT

                         (SELECT COUNT(*)
                         FROM [identity].[Users] As u
                         join [identity].[StudentProfiles] As s
                             ON u.Id = s.UserId
                          WHERE u.Status = @Status ) As ActiveStudents,



                          (SELECT COUNT(*)
                           FROM delivery.Sections
                           WHERE Status = 1 AND TermId =(
                                                        SELECT TOP 1 Id
                                                        FROM delivery.AcademicTerms
                                                        WHERE Status = @Status
                                                        ORDER BY StartDate DESC )) AS OpenSections ,


                            (SELECT COUNT(*)
                             FROM Finance.Invoices
                             WHERE PaidAmount < TotalAmount) As UnpaidInvoices ";




    var dashboard = await connection.QuerySingleAsync<Dashboard>(dashBoard, new { Status = 1 });

    Console.WriteLine($"Active Students: {dashboard.ActiveStudents}");
    Console.WriteLine($"Open Sections: {dashboard.OpenSections}");
    Console.WriteLine($"Unpaid Invoices: {dashboard.UnpaidInvoices}");

}
await GetDashboard();
record Dashboard(int ActiveStudents, int OpenSections, int UnpaidInvoices);
#endregion

#region D05
var currentTermId = await connection.ExecuteScalarAsync<int>(
   @"SELECT TOP 1 Id
     FROM delivery.AcademicTerms
     WHERE Status = @Status
     ORDER BY StartDate DESC",
   new { Status = 1 });

#region problem N +1

var stopwatch = Stopwatch.StartNew();


var sections = await connection.QueryAsync<Section>(
"SELECT * FROM delivery.Sections WHERE TermId = @TermId",
new { TermId = currentTermId });

foreach (var section in sections)
{
    var course = await connection.QueryFirstAsync<Course>(
                                                         "SELECT * FROM academic.Courses WHERE Id = @Id",
                                                          new { Id = section.CourseId });
    var students = await connection.ExecuteScalarAsync<int>(
                                                            "SELECT COUNT(*) FROM delivery.Enrollments WHERE SectionId = @Id",
                                                             new { Id = section.Id });

    Console.WriteLine($"{section.SectionCode} | {course.Code} | {course.Title} | {students}");
}

stopwatch.Stop();

Console.WriteLine($"Old Version took {stopwatch.ElapsedMilliseconds} ms");  // Old Version took 139495 ms
#endregion

#region Solution
var newStopwatch = Stopwatch.StartNew();

var sectionsWithDetails = await connection.QueryAsync(
    @"SELECT
          s.SectionCode,
          c.Code,
          c.Title,
          COUNT(e.Id) AS Students
      FROM delivery.Sections AS s
      JOIN academic.Courses AS c
          ON s.CourseId = c.Id
      LEFT JOIN delivery.Enrollments AS e
          ON s.Id = e.SectionId
      WHERE s.TermId = @TermId
      GROUP BY s.Id, s.SectionCode, c.Code, c.Title",
    new { TermId = currentTermId });

foreach (var section in sectionsWithDetails)
{
    Console.WriteLine(
        $"{section.SectionCode} | {section.Code} | {section.Title} | {section.Students}");
}

newStopwatch.Stop();

Console.WriteLine($"New Version took {newStopwatch.ElapsedMilliseconds} ms"); //New Version took 297 ms
#endregion


#endregion

#region D06
//Dapper uses Id as the default spliton so it splits when it finds the second Id
async Task GetCurrentTermSections()
{
    string currentTermSection = @"SELECT s.Id,
                                         s.CourseId,
                                         s.TermId,
                                         s.SectionCode,
                                         s.Capacity,
                                         s.Location,
                                         s.CreatedAtUtc,
                                         s.RowVersion,
                                         s.DeliveryMode,
                                         s.Status,

                                         c.Id,
                                         c.DepartmentId,
                                         c.Code,
                                         c.Title,
                                         c.Description,
                                         c.CreditHours,
                                         c.PassingScore,
                                         c.IsActive,
                                         c.CreatedAtUtc

                                  FROM delivery.Sections As s
                                  join academic.Courses As c
                                      ON s.CourseId = c.Id  
                                   WHERE s.TermId = (SELECT TOP 1 Id
                                                     FROM delivery.AcademicTerms
                                                     WHERE Status = @Status
                                                     ORDER BY StartDate DESC)";

    var sections = await connection.QueryAsync<Section, Course, Section>(currentTermSection,
         (section, course) =>
         {
             section.Course = course;
             return section;
         },
             new { Status = 1 });

    foreach (var section in sections)
    {
        Console.WriteLine($"{section.SectionCode} -> {section.Course.Title}");
    }
}

await GetCurrentTermSections();
#endregion

#region D07
// Without splitOn Dapper looks for Id by default but our split columns have different names

async Task GetTopUnpaidInvoices()
{
    string topUnpaidInvoices = @"SELECT TOP(10) 
                                        i.InvoiceNumber,
                                        i.TotalAmount,
                                        i.PaidAmount,
                                        i.TotalAmount - i.PaidAmount As Remaining ,
                                        s.StudentNumber ,
                                        u.FirstName ,
                                        u.LastName,
                                        u.Email 

                                 FROM finance.Invoices As i
                                 join [identity].[StudentProfiles] As s
                                      ON i.StudentId = s.Id
                                 join [identity].[Users] As u
                                      ON s.UserId = u.Id
                                 WHERE i.TotalAmount > i.PaidAmount 
                                       AND i.TermId = (
                                                        SELECT TOP 1 Id
                                                        FROM delivery.AcademicTerms
                                                        WHERE Status = @Status
                                                        ORDER BY StartDate DESC
                                                        )
                                 ORDER BY Remaining DESC ";


    var invoices = await connection.QueryAsync<Invoice, StudentProfile, User, Invoice>(topUnpaidInvoices,
             (invoice, student, user) =>
             {
                 student.User = user;
                 invoice.Student = student;
                 return invoice;
             },
            param: new { Status = 2 },
           splitOn: "StudentNumber,FirstName");

    foreach (var invoice in invoices)
    {
        Console.WriteLine($"Invoice Number: {invoice.InvoiceNumber}");
        Console.WriteLine($"Student Number: {invoice.Student.StudentNumber}");
        Console.WriteLine($"Student Name: {invoice.Student.User.FirstName} {invoice.Student.User.LastName}");
        Console.WriteLine($"Email: {invoice.Student.User.Email}");
        Console.WriteLine($"Remaining (EGP): {invoice.TotalAmount - invoice.PaidAmount}");
    }

}

await GetTopUnpaidInvoices();
#endregion

#region D08
async Task PayInvoice(decimal amount)
{
    if (amount <= 0)
    {
        Console.WriteLine("rejected: amount must be more than 0");
        return;
    }
    string oldestInvoice = @"SELECT Top(1)
                                  Id,
                                  InvoiceNumber,
                                  TotalAmount,
                                  PaidAmount,
                                  Status
                          FROM finance.Invoices
                          WHERE PaidAmount < TotalAmount
                          ORDER BY IssuedAtUtc";

    var invoice = await connection.QueryFirstOrDefaultAsync<Invoice>(oldestInvoice);

    if (invoice is null)
    {
        Console.WriteLine("No unpaid invoices found.");
        return;
    }


    using var transaction = await connection.BeginTransactionAsync();

    string insertPayment = @"INSERT INTO finance.Payments
                                      (InvoiceId, PaymentMethodId, Amount, CreatedByUserId)
                                          VALUES
                                      (@InvoiceId, @PaymentMethodId, @Amount, @CreatedByUserId)


                          SELECT CAST(SCOPE_IDENTITY() AS BIGINT ) ";

    var paymentId = await connection.ExecuteScalarAsync<long>(insertPayment,
    new
    {
        InvoiceId = invoice.Id,
        PaymentMethodId = 1,
        Amount = amount,
        CreatedByUserId = 1
    },
    transaction);


    string updateInvoice = @"UPDATE finance.Invoices
                            SET PaidAmount = PaidAmount + @Amount
                            FROM finance.Invoices
                            WHERE Id = @Id 
                            AND TotalAmount - PaidAmount >= @Amount";

    var rowsUpdated = await connection.ExecuteAsync(updateInvoice,
    new
    {
        Id = invoice.Id,
        Amount = amount
    },
    transaction);

    if (rowsUpdated == 0)
    {
        await transaction.RollbackAsync();

        string countPayments = @"SELECT COUNT(*)
                                 FROM finance.Payments
                                 WHERE InvoiceId = @InvoiceId";

        var paymentsCount = await connection.ExecuteScalarAsync<int>(countPayments, new { InvoiceId = invoice.Id });

        Console.WriteLine(
            $"rolled back: payment is more than the remaining amount (payments still {paymentsCount})"
        );

        return;
    }

    invoice.PaidAmount += amount;

    decimal remaining = invoice.TotalAmount - invoice.PaidAmount;


    if (remaining == 0)
    {
        string markInvoicePaid = @"UPDATE finance.Invoices
                                  SET Status = @Status
                                  WHERE Id = @Id";

        await connection.ExecuteAsync(
            markInvoicePaid,
            new
            {
                Id = invoice.Id,
                Status = (byte)2
            },
            transaction
        );
    }

    await transaction.CommitAsync();

    if (remaining == 0)
    {
        Console.WriteLine(
            $"payment {paymentId} recorded, invoice {invoice.InvoiceNumber} is fully paid"
        );
    }
    else
    {
        Console.WriteLine(
            $"payment {paymentId} recorded, remaining {remaining} EGP"
        );
    }


}

await PayInvoice(2275m);
#endregion

#region D09

async Task GetCS101TermStats()
{
    string cs101TermStats = @"SELECT t.TermCode ,
                              sum(CASE WHEN es.Code = 'ENROLLED' THEN 1 ELSE 0 END) AS Enrolled,
                              sum(CASE WHEN es.Code = 'COMPLETED' THEN 1 ELSE 0 END) AS Completed,
                              sum(CASE WHEN es.Code = 'FAILED' THEN 1 ELSE 0 END) AS Failed,
                              Avg(e.FinalScore) AS AverageScore

                             From delivery.Enrollments e
                             join delivery.Sections s ON e.SectionId = s.Id
                             join academic.Courses c ON s.CourseId = c.Id
                             join delivery.AcademicTerms t ON s.TermId = t.Id
                             join ref.EnrollmentStatuses es ON e.EnrollmentStatusId = es.Id
                             Where c.Code = @CourseCode
                             Group By t.TermCode
                             Having COUNT(*) >= 20 ";

    var results = await connection.QueryAsync<TermStats>(cs101TermStats,
                                                         new { CourseCode = "CS101" }); Console.WriteLine($"Rows returned: {results.Count()}");
    Console.WriteLine("Query executed");
    foreach (var item in results)
    {
        Console.WriteLine(
            $"{item.TermCode} | Enrolled: {item.Enrolled} | Completed: {item.Completed} | Failed: {item.Failed} | Average: {item.AverageScore:F2}"
        );
    }
}

await GetCS101TermStats();

record TermStats(string TermCode, int Enrolled, int Completed, int Failed, decimal? AverageScore);

#endregion

#region D010
async Task RetireCourses()
{
    string[] codes = { "CS999", "OLD101", "OLD102" };

    string retireCoursesQuery = @" UPDATE academic.Courses
                                   SET IsActive = 0
                                   WHERE Code IN @Codes
                                   AND IsActive = 1";

    int affectedRows = await connection.ExecuteAsync(retireCoursesQuery, new { Codes = codes });

    Console.WriteLine($"{affectedRows} courses retired");
}

await RetireCourses();
#endregion

#region Bulk

string filePath = System.IO.Path.Combine(Directory.GetCurrentDirectory(),
    "..",
    "..",
    "..",
    "student-updates.xlsx");

var excelStudentRows = new List<(int RowNumber, string StudentNumber, string Gpa, string Phone)>();

using (var workBook = new XLWorkbook(filePath))
{
    var workSheet = workBook.Worksheet("Students");

    int lastRow = workSheet.LastRowUsed()?.RowNumber() ?? 0;


    for (int row = 2; row <= lastRow; row++)
    {
        string studentNumber = workSheet.Cell(row, 1).GetString().Trim();

        string gpa = workSheet.Cell(row, 2).GetString();

        string phone = workSheet.Cell(row, 3).GetFormattedString();

        excelStudentRows.Add((row, studentNumber, gpa, phone));


    }

    Console.WriteLine($"Rows in file: {lastRow - 1}");

}

Console.WriteLine($"Rows read: {excelStudentRows.Count}");


string getStudentProfiles = @"SELECT StudentNumber, CurrentGpa
                              FROM [identity].[StudentProfiles]";

var existingProfiles = (await connection.QueryAsync<StudentProfile>(getStudentProfiles))
                      .ToList();

var studentNumbers = existingProfiles
                     .Select(profile => profile.StudentNumber)
                     .ToHashSet(StringComparer.OrdinalIgnoreCase);

Console.WriteLine($"students: {studentNumbers.Count}");

var existingGpas = existingProfiles
                   .ToDictionary(
                       profile => profile.StudentNumber,
                       profile => profile.CurrentGpa,
                       StringComparer.OrdinalIgnoreCase);


var validExcelRows = new List<(int RowNumber, string StudentNumber, decimal? Gpa, string? Phone)>();

var rejectedExcelRows = new List<int>();

foreach (var row in excelStudentRows)
{
    if (!studentNumbers.Contains(row.StudentNumber))
    {
        rejectedExcelRows.Add(row.RowNumber);
        continue;
    }


    decimal? gpa = null;
    decimal parsedGpa = 0;

    bool isValidGpa = string.IsNullOrWhiteSpace(row.Gpa) ||
                      (decimal.TryParse(row.Gpa, out parsedGpa) &&
                       parsedGpa >= 0 && parsedGpa <= 4);

    if (!isValidGpa)
    {
        rejectedExcelRows.Add(row.RowNumber);
        continue;
    }

    if (!string.IsNullOrWhiteSpace(row.Gpa))
    {
        gpa = parsedGpa;
    }

    validExcelRows.Add((row.RowNumber, row.StudentNumber, gpa,
       string.IsNullOrWhiteSpace(row.Phone) ? null : row.Phone));
}

Console.WriteLine($"Valid rows: {validExcelRows.Count}");
Console.WriteLine($"Rejected rows: {rejectedExcelRows.Count}");

var uniqueExcelRows = validExcelRows
                     .GroupBy(row => row.StudentNumber, StringComparer.OrdinalIgnoreCase)
                     .Select(group => group.Last())
                     .ToList();

int duplicatesRemoved = validExcelRows.Count - uniqueExcelRows.Count;

Console.WriteLine($"Duplicates removed: {duplicatesRemoved}");
Console.WriteLine($"Sent to database: {uniqueExcelRows.Count}");


var updateRows = uniqueExcelRows
   .Select(row => new StudentProfileUpdate(
       row.StudentNumber,
       row.Gpa ?? existingGpas[row.StudentNumber],
       row.Phone))
    .ToList();

using var transaction = connection.BeginTransaction();
try
{

    var updatedCount = await connection.BulkUpdateAsync(
       "[identity].[StudentProfiles]",
       updateRows,
       qualifiers: row => row.StudentNumber,
       transaction: transaction);


    transaction.Commit();
    Console.WriteLine($"Updated in database: {updatedCount:N0}");

}

catch
{
    transaction.Rollback();
    throw;
}


record StudentProfileUpdate(string StudentNumber, decimal? CurrentGpa, string? EmergencyContactPhone);
#endregion







