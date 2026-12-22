using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Messenger.Core.Models;

namespace Messenger.Infrastructure.Data;

public class MessengerDbContext : IdentityDbContext<IdentityUser, IdentityRole, string>
{
    public MessengerDbContext(DbContextOptions<MessengerDbContext> options)
        : base(options) { }

    public new DbSet<User> Users => Set<User>();
    public new DbSet<Role> Roles => Set<Role>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<LogEntry> LogEntries => Set<LogEntry>();
    public DbSet<UploadedFile> UploadedFiles => Set<UploadedFile>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // ← ОБЯЗАТЕЛЬНО!

        // Настройка User
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();

            entity.HasIndex(u => u.IdentityUserId)
                  .IsUnique();

            entity.HasOne(u => u.Role)
                  .WithMany(r => r.Users)
                  .HasForeignKey(u => u.RoleId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<IdentityUser>()
                  .WithMany()
                  .HasForeignKey(u => u.IdentityUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Настройка Message
        modelBuilder.Entity<Message>(entity =>
        {
            entity.HasOne(m => m.Sender)
                  .WithMany(u => u.SentMessages)
                  .HasForeignKey(m => m.SenderId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(m => m.Receiver)
                  .WithMany(u => u.ReceivedMessages)
                  .HasForeignKey(m => m.ReceiverId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(m => m.Timestamp);
        });

        // Настройка UploadedFile
        modelBuilder.Entity<UploadedFile>(entity =>
        {
            entity.HasOne(f => f.User)
                  .WithMany()
                  .HasForeignKey(f => f.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Настройка LogEntry
        modelBuilder.Entity<LogEntry>(entity =>
        {
            entity.HasIndex(l => l.Timestamp);
            entity.HasIndex(l => l.IpAddress);
        });
    }
}