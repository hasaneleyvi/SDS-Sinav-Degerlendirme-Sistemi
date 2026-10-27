using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;

namespace Sds.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseInstructor> CourseInstructors => Set<CourseInstructor>();
    public DbSet<Student> Students => Set<Student>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Role).HasConversion<string>();
        });

        modelBuilder.Entity<AcademicTerm>(e =>
        {
            e.HasIndex(x => new { x.Year, x.Semester }).IsUnique();
            e.Property(x => x.Semester).HasConversion<string>();
        });

        modelBuilder.Entity<Course>(e =>
        {
            e.HasIndex(x => new { x.Code, x.AcademicTermId, x.EducationType }).IsUnique();
            e.Property(x => x.EducationType).HasConversion<string>();
            e.HasOne(x => x.AcademicTerm)
                .WithMany(t => t.Courses)
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CourseInstructor>(e =>
        {
            e.HasKey(x => new { x.CourseId, x.UserId });
            e.HasOne(x => x.Course).WithMany(c => c.CourseInstructors).HasForeignKey(x => x.CourseId);
            e.HasOne(x => x.User).WithMany(u => u.CourseInstructors).HasForeignKey(x => x.UserId);
        });

        modelBuilder.Entity<Student>(e =>
        {
            e.HasIndex(x => x.StudentNumber).IsUnique();
        });
    }
}
