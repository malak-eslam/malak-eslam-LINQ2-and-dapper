using LmsLinq;
using LmsLinq.Data;
using LmsLinq.Models;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.RegularExpressions;
Console.OutputEncoding = System.Text.Encoding.UTF8;

// Pure C# (.NET 10) in-memory LMS — practice LINQ against real-shaped data.
var db = LmsDb.CreateSeeded(seed: 42);


// gpa > 2


// selectMany => allow projection
// source => studentProfile
// target => ernrollments

var names = db.DepartmentList
    .Where(d => d.Code == "CS")
    .SelectMany(d => d.Courses)
    .SelectMany(c => c.Sections)
    .Where(s => s.Term.TermCode == "2026-SPRING")
    .SelectMany(s => s.Instructors)
    .Select(t => t.Instructor.User.FirstName)
    .Distinct();

#region Q1
var availableCourse = db.CourseList
                     .Where(course => course.IsActive &&
                                      course.CreditHours >= 3 &&
                                      course.Modules.Any(module => module.IsPublished) &&
                                      course.Department.Code == "AI")

                     .Select(course => new CourseDetailes(
                             course.Code,
                             course.Title,
                             course.CreditHours,
                             course.Modules.Count(module => module.IsPublished)

                     )).OrderByDescending(course => course.CreditHours)
                       .ThenBy(course => course.Title)
                       .ToList();


foreach (var course in availableCourse)
{
    Console.WriteLine(
         $"{course.Code} | {course.Title} | {course.CreditHours} | Published Modules: {course.PublishedModules}");
}

record CourseDetailes(string Code, string Title, decimal CreditHours, int PublishedModules);

#endregion

#region Q2
var csInstructors = db.SectionList
                     .Where(section => section.Term.TermCode == "2026-SPRING" &&
                             section.Course.Department.Code == "CS")
                     .SelectMany(section => section.Instructors,
                       (section, instructor) => new
                       {
                           Section = section,
                           Instructor = instructor
                       })
                     .GroupBy(item => item.Instructor.Instructor)
                     .Select(group => new InstructorDetails
                     (
                         group.Key.User.FirstName + " " + group.Key.User.LastName,
                         group.Key.AcademicTitle ?? "Not Specified",
                         group.Count(),
                         group.Select(item => item.Section.Course).Distinct().Count()

                     )).OrderByDescending(instructor => instructor.Sections);

foreach (var instructor in csInstructors)
{
    Console.WriteLine(
           $"{instructor.Instructor} | {instructor.AcademicTitle} | Sections: {instructor.Sections} | Different Courses: {instructor.DifferentCourses}");
}
record InstructorDetails(string Instructor, string AcademicTitle, int Sections, int DifferentCourses);
#endregion

#region Q3
var departmentTermAvgScores = db.EnrollmentList
                              .Where(enrollment => enrollment.FinalScore != null)
                              .GroupBy(enrollment => new
                              {
                                  Term = enrollment.Section.Term.TermCode,
                                  Department = enrollment.Section.Course.Department.Code

                              })
                              .Where(group => group.Count() >= 50)
                              .Select(group => new DepartmentTermAvgScore(

                                  group.Key.Term,
                                  group.Key.Department,
                                  group.Count(),
                                  group.Average(enrollment => enrollment.FinalScore!.Value)

                              )).OrderBy(score => score.Term)
                                .ThenByDescending(score => score.AverageScore)
                                .ToList();


foreach (var score in departmentTermAvgScores)
{
    Console.WriteLine($"{score.Term} | {score.Department} | Graded: {score.Graded} | Average Score: {score.AverageScore:F2}");
}


public record DepartmentTermAvgScore(string Term, string Department, int Graded, decimal AverageScore);
#endregion

#region Q4
var owedStudent = db.InvoiceList
                  .AggregateBy(invoice => invoice.Student,
                              student => (Invoices: 0, Owed: 0m),
                              (accumulator, invoice) => (
                                                          Invoices: accumulator.Invoices + 1,
                                                          Owed: accumulator.Owed + (invoice.TotalAmount - invoice.PaidAmount)

                  )).Where(student => student.Value.Owed > 15000)
                   .Select(student => new OwedStudent(

                       student.Key.StudentNumber,
                       student.Key.User.FirstName + " " + student.Key.User.LastName,
                       student.Value.Invoices,
                       student.Value.Owed

                   )).OrderByDescending(student => student.Owed)
                     .ToList();

foreach (var student in owedStudent)
{
    Console.WriteLine(
       $"{student.StudentNumber} | {student.StudentName} | {student.Invoices} | {student.Owed:N0} EGP");
}
public record OwedStudent(string StudentNumber, string StudentName, int Invoices, decimal Owed);

#endregion

#region Q5
#region LeftJoin
var termInviceReport = db.AcademicTermList
                         .LeftJoin(
                                    db.InvoiceList,
                                    term => term.Id,
                                    invoice => invoice.TermId,
                                    (term, invoice) => new
                                    {
                                        Term = term,
                                        Invoice = invoice
                                    })
                         .GroupBy(item => item.Term)
                         .Select(group => new
                         {
                             Term = group.Key.TermCode,

                             Invoices = group.Count(item => item.Invoice != null),

                             Billed = group.Sum(item => item.Invoice != null
                                 ? item.Invoice.TotalAmount : 0m),

                             Collected = group.Sum(item => item.Invoice != null
                                 ? item.Invoice.PaidAmount : 0m)
                         });

#endregion

#region Group join , select many ,DefaultIfEmpty
// i use it beceause i have .Net 9 

var termFinanceReport = db.AcademicTermList
                        .GroupJoin(
                          db.InvoiceList,
                          term => term.Id,
                          invoice => invoice.TermId,
                          (term, invoices) => new
                          {

                              Term = term,
                              Invoices = invoices

                          }).SelectMany(
                               termWithInvoice => termWithInvoice.Invoices.DefaultIfEmpty(),
                                (termWithInvoices, invoice) => new
                                {
                                    Term = termWithInvoices.Term,
                                    Invoice = invoice

                                }).GroupBy(item => item.Term)
                          .Select(group => new TermFinanceReport
                          (
                              group.Key.TermCode,
                              group.Count(invoice => invoice.Invoice != null),
                              group.Sum(invoice => invoice.Invoice != null ? invoice.Invoice.TotalAmount : 0m),
                              group.Sum(invoice => invoice.Invoice != null ? invoice.Invoice.PaidAmount : 0m)

                          )).ToList();


foreach (var term in termFinanceReport)
{
    Console.WriteLine(
           $"{term.Term} | {term.Invoices} | {term.Billed:N0} | {term.Collected:N0}");
}
public record TermFinanceReport(string Term, int Invoices, decimal Billed, decimal Collected);
#endregion

#endregion

#region Q6
var studentResults = db.EnrollmentList
                      .Where(enrollment => enrollment.FinalScore != null &&
                        enrollment.FinalScore < enrollment.Section.Course.PassingScore)
                     .Join(
                          db.EnrollmentList
                          .Where(enrollment => enrollment.FinalScore != null &&
                             enrollment.FinalScore >= enrollment.Section.Course.PassingScore),

                          failed => new
                          {
                              failed.StudentId,
                              CourseCode = failed.Section.Course.Code
                          },

                          passed => new
                          {
                              passed.StudentId,
                              CourseCode = passed.Section.Course.Code
                          },

                          (failed, passed) => new
                          {
                              Failed = failed,
                              Passed = passed
                          }
                     ).Where(result =>
                               result.Failed.Section.Term.StartDate < result.Passed.Section.Term.StartDate)

                     .Select(result => new StudentCourseResult(
                             result.Failed.Student.StudentNumber,
                             result.Failed.Section.Course.Code,
                             result.Failed.Section.Term.TermCode,
                             result.Passed.Section.Term.TermCode,
                             result.Passed.FinalScore!.Value
                     )).ToList();


foreach (var result in studentResults)
{
    Console.WriteLine(
        $"{result.StudentNumber} | {result.CourseCode} | {result.FailedIn} | {result.PassedIn} | {result.PassingScore:F2}");
}
public record StudentCourseResult(string StudentNumber,
                                   string CourseCode,
                                   string FailedIn,
                                   string PassedIn,
                                   decimal PassingScore);

#endregion

#region Q7
var remainingCourses = db.ProgramMembershipList
                       .Where(programMembership => programMembership.Student.StudentNumber == "S202000001" &&
                              programMembership.IsActive)
                       .SelectMany(programMembership => programMembership.Program.ProgramCourses)
                       .Where(programCourse => programCourse.IsRequired)
                       .ExceptBy(
                                  db.EnrollmentList
                                   .Where(enrollment => enrollment.Student.StudentNumber == "S202000001" &&
                                     enrollment.EnrollmentStatus.Code == "Completed")
                                   .Select(enrollment => enrollment.Section.CourseId),
                                    programCourse => programCourse.CourseId

                       ).Select(programCourse => new RemainingCourse(
                                programCourse.RecommendedTerm,
                                programCourse.Course.Code,
                                programCourse.Course.Title


                       )).OrderBy(course => course.RecommendedTerm)
                         .ThenBy(course => course.CourseCode)
                         .ToList(); ;

foreach (var course in remainingCourses)
{
    Console.WriteLine($"{course.RecommendedTerm} | {course.CourseCode} | {course.CourseTitle}");
}

public record RemainingCourse(byte? RecommendedTerm, string CourseCode, string CourseTitle);
#endregion

#region Q8
var busiestSection = db.SectionList
 .Where(section => section.Term.TermCode == "2026-SPRING")
 .Select(section => new
 {
     Section = section,
     StudentsCount = section.Enrollments.Count(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")

 }).OrderByDescending(section => section.StudentsCount)
    .ThenBy(section => section.Section.SectionCode)
    .First();

var enrolledStudents = busiestSection.Section.Enrollments
                     .Where(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
                     .Select(enrollment => new
                     {
                         Section = busiestSection.Section.SectionCode,
                         Role = "Student",
                         Email = enrollment.Student.User.Email
                     });


var enrolledInstructors = busiestSection.Section.Instructors
                        .Select(instructor => new
                        {
                            Section = busiestSection.Section.SectionCode,
                            Role = "Instructor",
                            Email = instructor.Instructor.User.Email
                        });




var sectionContacts = enrolledInstructors
                         .UnionBy(enrolledStudents, person => person.Email);

foreach (var person in sectionContacts)
{
    Console.WriteLine($"{person.Section} | {person.Role} | {person.Email}");
}


#endregion

#region Q9
var studentCourses = db.EnrollmentList
                     .Where(enrollment => enrollment.FinalScore != null &&
                            enrollment.EnrollmentStatus.Code == "COMPLETED")
                    .ToLookup(
                               enrollment => (enrollment.StudentId, enrollment.Section.CourseId),
                               enrollment => enrollment.FinalScore!.Value
                    );

var missingCourses = db.EnrollmentList
                    .Where(enrollment => enrollment.Section.Term.TermCode == "2026-SPRING" &&
                           enrollment.Section.Course.Department.Code == "CS" &&
                           enrollment.EnrollmentStatus.Code == "ENROLLED")
                    .SelectMany(enrollment =>
                                          enrollment.Section.Course.Prerequisites,
                     (enrollment, prerequisite) => new
                     {
                         Enrollment = enrollment,
                         Prerequisite = prerequisite
                     })
                    .Where(coursePrerequisite => !studentCourses[
                                          (coursePrerequisite.Enrollment.StudentId,
                                          coursePrerequisite.Prerequisite.PrerequisiteCourseId)]
                    .Any(score => score >= coursePrerequisite.Prerequisite.MinimumGradePercent))
                    .Select(coursePrerequisite => new
                    {
                        StudentNumber = coursePrerequisite.Enrollment.Student.StudentNumber,
                        EnrolledCourse = coursePrerequisite.Enrollment.Section.Course.Code,
                        MissingPrerequisite = coursePrerequisite.Prerequisite.PrerequisiteCourse.Code,
                        MinimumGrade = coursePrerequisite.Prerequisite.MinimumGradePercent
                    }).Distinct()
                      .OrderBy(coursePrerequisite => coursePrerequisite.StudentNumber)
                      .ThenBy(coursePrerequisite => coursePrerequisite.EnrolledCourse)
                      .ToList();

foreach (var coursePrerequisite in missingCourses)
{
    Console.WriteLine(
           $"{coursePrerequisite.StudentNumber} | " +
           $"{coursePrerequisite.EnrolledCourse} | " +
           $"{coursePrerequisite.MissingPrerequisite} | " +
           $"{coursePrerequisite.MinimumGrade}");
}
#endregion

#region Q10
var result = db.SectionList
                             .Where(section => section.Term.TermCode == "2026-SPRING")
                            .ToDictionary(
                                section => section,
                                section => section.Enrollments.Count(
                                                           enrollment => enrollment.EnrollmentStatus.CountsTowardCapacity

                             )).Where(section => section.Value > section.Key.Capacity)
                              .Select(section => new
                              {
                                  Section = section.Key.SectionCode,
                                  CourseCode = section.Key.Course.Code,
                                  Capacity = section.Key.Capacity,
                                  Enrolled = section.Value,
                                  OverBy = section.Value - section.Key.Capacity
                              }).OrderByDescending(section => section.OverBy)
                                .ThenBy(section => section.Section)
                                .ToList();


foreach (var section in result)
{
    Console.WriteLine(
       $"{section.Section} | {section.CourseCode} | {section.Capacity} | {section.Enrolled} | {section.OverBy}");
}
;

#endregion

#region Q11
var gradeCounts = db.EnrollmentList
                    .Where(enrollment => enrollment.FinalGrade != null &&
                                 enrollment.Section.Term.TermCode == "2025-SPRING" &&
                                 enrollment.Section.Course.Department.Code == "CS")
                    .CountBy(grade => grade.FinalGrade!);

var totalStudents = gradeCounts.Sum(grade => grade.Value);

var gradesReport = gradeCounts
                             .Select(grade => new GradeDistribution(
                             grade.Key,
                             grade.Value,
                             (decimal)grade.Value / totalStudents * 100
                         )).OrderBy(grade => grade.Grade)
                           .ToList();


foreach (var grade in gradesReport)
{
    Console.WriteLine($"{grade.Grade} | {grade.Students} | {grade.Percent:F1}%");
}

record GradeDistribution(string Grade, int Students, decimal Percent);

#endregion

#region Q12
var studyPaths = db.ProgramList
                .Where(program => program.IsActive)
                .SelectMany(program => program.ProgramCourses,
                           (program, programCourse) => new
                           {
                               ProgramCode = program.Code,
                               ProgramCourse = programCourse
                           })
                .Where(program => program.ProgramCourse.IsRequired)
                .GroupBy(program => program.ProgramCode)
                .Select(group => new
                {
                    ProgramCode = group.Key,
                    StudyPath = group
                   .OrderBy(program => program.ProgramCourse.RecommendedTerm)
                   .Take(5)
                   .Select(program => program.ProgramCourse.Course.Code)
                   .Aggregate((studyPath, courseCode) => studyPath + "  → " + courseCode)

                }).OrderBy(program => program.ProgramCode)
                  .ToList();

foreach (var program in studyPaths)
{
    Console.WriteLine($"{program.ProgramCode} | {program.StudyPath}");
}
#endregion

#region Q13
var busiestAndQuietestSections = db.SectionList
                                 .Where(section => section.Course.Department.Code == "CS" &&
                                        section.Term.TermCode == "2026-SPRING"

                                 ).GroupBy(section => section.Course)
                                  .Where(group => group.Count() > 1)
                                  .Select(group =>
                                  {
                                      var sections = group.Select(section => new
                                      {
                                          Section = section,
                                          StudentsCount = section.Enrollments.Count(
                                              enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
                                      }).ToList();

                                      return new
                                      {
                                          CourseCode = group.Key.Code,
                                          Busiest = sections.MaxBy(section => section.StudentsCount),
                                          Quietest = sections.MinBy(section => section.StudentsCount)
                                      };
                                  }).OrderBy(course => course.CourseCode)
                                   .ToList();


foreach (var course in busiestAndQuietestSections)
{
    Console.WriteLine(
        $"{course.CourseCode} | {course.Busiest!.Section.SectionCode} | {course.Busiest.StudentsCount} | {course.Quietest!.Section.SectionCode} | {course.Quietest.StudentsCount}");
}
#endregion

#region Q14
var studentsHallDistribution = db.EnrollmentList
                               .Where(enrollment => enrollment.Section.Course.Code == "CS101" &&
                                                    enrollment.Section.Term.TermCode == "2026-SPRING" &&
                                                    enrollment.EnrollmentStatus.Code == "ENROLLED"
                               ).OrderBy(enrollment => enrollment.Student.User.LastName)
                                .ThenBy(enrollment => enrollment.Student.User.FirstName)
                                .Chunk(40)
                                .Select((hall, index) => new HallDetails(
                                       $"Hall {index + 1}",
                                               hall.Length,
                                               hall.First().Student.StudentNumber,
                                               hall.Last().Student.StudentNumber
                                )).ToList();

foreach (var hall in studentsHallDistribution)
{
    Console.WriteLine($"{hall.Hall} | {hall.SeatsUsed} | {hall.FirstStudent} | {hall.LastStudent}");
}

record HallDetails(string Hall, int SeatsUsed, string FirstStudent, string LastStudent);
#endregion

#region Q15
var students = db.StudentList
                 .Where(student => student.CurrentGpa != null)
                 .OrderByDescending(student => student.CurrentGpa)
                 .ThenBy(student => student.StudentNumber)
                 .Index()
                 .ToList();

var pageThree = students
                      .Skip(20)
                      .Take(10)
                      .Select(student => new StudentRank(
                              student.Index + 1,
                              student.Item.StudentNumber,
                              student.Item.User.FirstName + " " + student.Item.User.LastName,
                              student.Item.CurrentGpa!.Value));

foreach (var student in pageThree)
{
    Console.WriteLine($"{student.Rank} | {student.StudentNumber} | {student.StudentName} | {student.GPA:F2}");
}

var student100 = students.ElementAtOrDefault(99);

Console.WriteLine($"{student100!.Index + 1} | {student100.Item.StudentNumber} | {student100.Item.User.FirstName} {student100.Item.User.LastName} | {student100.Item.CurrentGpa:F2}");

record StudentRank(int Rank, string StudentNumber, string StudentName, decimal GPA);

#endregion

#region Q16
var q = db.EnrollmentList
          .Where(enrollment => enrollment.FinalScore != null)
          .GroupBy(enrollment => enrollment.Section.Course.Code)
          .OrderByDescending(group => group.Count())
            .FirstOrDefault()
            .GroupBy(enrollment => enrollment.Section.Term.TermCode)
            .Select(group => new
            {
                Term = group.Key,
                StartDate = group.First().Section.Term.StartDate,
                AverageScore = group.Average(enrollment => enrollment.FinalScore)

            }).OrderBy(group => group.StartDate)
              .TakeLast(5)
              .ToList();


var result = q?
    .Zip(q.Skip(1),
        (previous, current) => new
        {
            Term = current.Term,
            AverageScore = current.AverageScore,
            Change = current.AverageScore - previous.AverageScore
        })
    .TakeLast(4)
    .ToList();


foreach (var item in result)
{
    Console.WriteLine(
        $"{item.Term} | {item.AverageScore:F2} | {item.Change:+0.00;-0.00}");
}


#endregion

#region Q17
//I used the exact Payment Method code MOBILE_WALLET from the database
//but filtering by PaymentMethod.Code didnot return any results
//When I used PaymentMethodId == 4 instead
//i got the expected output i canant detect the problem.

var studentsPaidWithMobileWallet = db.PaymentList
                                   .Where(payment => payment.PaymentMethod.Code == "Bank transfer")
                                   .Select(payment => payment.Invoice.StudentId)
                                   .ToHashSet();
Console.WriteLine($"Wallet students: {studentsPaidWithMobileWallet.Count}");

var unpaidInvoices = db.InvoiceList
                     .Where(invoice => invoice.TotalAmount - invoice.PaidAmount > 0 &&
                            studentsPaidWithMobileWallet.Contains(invoice.StudentId))
                      .GroupBy(invoice => invoice.StudentId)
                      .Select(group => new StudentInvoice
                      {
                           group.First().Student.StudentNumber,
                           group.First().Student.User.FirstName + " " + group.First().Student.User.LastName,
                           group.Count(),
                           group.Sum(invoice => invoice.TotalAmount - invoice.PaidAmount)
                      }).OrderByDescending(student => student.Remaining)
                        .ToList();


foreach (var student in unpaidInvoices)
{
    Console.WriteLine($"{student.StudentNumber} | {student.StudentName} | {student.OpenInvoices} | {student.Remaining:N0}");
}

record StudentInvoice(string StudentNumber, string StudentName, int OpenInvoices, decimal Remaining);


#endregion

#region Q18
var atRiskStudents = db.EnrollmentList
                      .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
                      .DistinctBy(enrollment => enrollment.StudentId)
                       .Where(enrollment =>
                                    enrollment.EnrollmentStatus.Code == "DROPPED" ||
                                    enrollment.EnrollmentStatus.Code == "WITHDRAWN"
                       ).Select(enrollment => new
                       {
                           StudentNumber = enrollment.Student.StudentNumber,
                           CourseCode = enrollment.Section.Course.Code,
                           Status = enrollment.EnrollmentStatus.Code,
                           EnrolledOn = enrollment.EnrolledAtUtc
                       });


foreach (var student in atRiskStudents)
{
    Console.WriteLine($"{student.StudentNumber} | {student.CourseCode} | {student.Status} | {student.EnrolledOn:yyyy-MM-dd}");
}

#endregion  

#region Q19
var hardestQuestions = db.AttemptAnswerList
                      .GroupBy(answer => answer.QuestionId)
                      .Select(group => new
                      {
                          QuestionId = group.Key,
                          Question = group.First().Question,
                          Answers = group.Count(),
                          CorrectCount = group.Count(answer => answer.SelectedChoice != null &&
                                                               answer.SelectedChoice.IsCorrect)
                      }).Where(question => question.Answers >= 50)
                        .Select(question => new
                        {
                            question.QuestionId,
                            Prompt = question.Question.Prompt.Length > 30
                              ? question.Question.Prompt[..30] : question.Question.Prompt,
                            question.Answers,
                            Correct = (decimal)question.CorrectCount / question.Answers * 100
                        }).OrderBy(question => question.Correct)
                          .Take(10);

foreach (var question in hardestQuestions)
{
    Console.WriteLine($"{question.QuestionId} | {question.Prompt} | {question.Answers} | {question.Correct:F1}%");
}
#endregion

#region Q20
var result = db.ProgramList
               .Where(program => program.IsActive)
               .SelectMany(program => program.Memberships
               .Where(membership => membership.IsActive)
               .Select(membership => new
               {
                   ProgramCode = program.Code,
                   StudentNumber = membership.Student.StudentNumber,
                   StudentName = membership.Student.User.FirstName + " " + membership.Student.User.LastName,
                   FirstTermCourses = program.ProgramCourses
                                     .Where(programCourse => programCourse.IsRequired &&
                                                             programCourse.RecommendedTerm == 1
                                     ).Count(),

                   PassedAllCourses = program.ProgramCourses
                                    .Where(programCourse => programCourse.IsRequired &&
                                                            programCourse.RecommendedTerm == 1)
                .All(programCourse =>
                        membership.Enrollments.Any(enrollment =>
                        enrollment.Section.CourseId == programCourse.CourseId &&
                         enrollment.EnrollmentStatus.Code == "COMPLETED" &&
                        enrollment.FinalScore >= programCourse.Course.PassingScore))

               })).Where(student => student.PassedAllCourses);

foreach (var student in result)
{
    Console.WriteLine(
        $"{student.ProgramCode} | {student.StudentNumber} | " +
        $"{student.StudentName} | {student.FirstTermCourses}");
}
#endregion

