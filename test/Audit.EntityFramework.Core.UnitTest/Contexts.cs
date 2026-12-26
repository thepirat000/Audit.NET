using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Audit.EntityFramework.Core.UnitTest
{
#if EF_CORE_8_OR_GREATER
    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexTypes : AuditDbContext
    {
        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            [Required]
            public required Address Address { get; set; }
        }

        //[ComplexType]
        public record Address
        {
            public string Line1 { get; init; }
            [AuditIgnore]
            public string Line2 { get; init; }
            public string City { get; init; }
            [Required]
            public required Country Country { get; init; }
            public string PostCode { get; init; }
        }

        //[ComplexType]
        public record Country
        {
            public string Name { get; init; }
            public string Alias { get; init; }
        }

        [AuditIgnore]
        public class AuditLog
        {
            [Key]
            public int AuditId { get; set; }
            public string TableName { get; set; }
            public string Action { get; set; }
            [Required]
            public Address Address { get; set; }
            public string Name { get; set; }
        }

        public DbSet<Person> People { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(nameof(Context_ComplexTypes));
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>().ComplexProperty(e => e.Address).ComplexProperty(a => a.Country);
            modelBuilder.Entity<AuditLog>().ComplexProperty(e => e.Address).ComplexProperty(a => a.Country);
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexTypes_DuplicateNames : AuditDbContext
    {
        public class Loan
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string LoanType { get; set; }
            [Required]
            public required LoanData LoanData { get; set; }
        }

        public record LoanData
        {
            public string LoanType { get; init; }
            [Required]
            public required BorrowerInfo PrimaryBorrower { get; init; }
            [Required]
            public required BorrowerInfo CoBorrower1 { get; init; }
        }

        public record BorrowerInfo
        {
            public string Email { get; init; }
        }

        public DbSet<Loan> Loans { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(nameof(Context_ComplexTypes_DuplicateNames));
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Loan>().ComplexProperty(e => e.LoanData, loanData =>
            {
                loanData.ComplexProperty(e => e.PrimaryBorrower);
                loanData.ComplexProperty(e => e.CoBorrower1);
            });
        }
    }
#endif

#if EF_CORE_10_OR_GREATER
    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexTypes_Json : AuditDbContext
    {
        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            [Required]
            public required Address Address { get; set; }
            [Required]
            public required Contact Contact { get; set; }
        }

        public record Address
        {
            public string Street { get; init; }
            [Required]
            public required Country Country { get; init; }
        }

        public record Country
        {
            public string Name { get; init; }
            public string Code { get; init; }
            [Required]
            public required CountryInfo CountryInfo { get; init; }
        }

        public record CountryInfo
        {
            public string Info { get; init; }
        }

        public record Contact
        {
            public int Number { get; init; }
            [Required]
            public required ContactType ContactType { get; init; }
        }

        public record ContactType
        {
            public int Type { get; init; }
            public string Description { get; init; }
        }

        public DbSet<Person> People { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(nameof(Context_ComplexTypes_Json));
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>(e =>
            {
                e.ComplexProperty(p => p.Address, a => a.ToJson());
                e.ComplexProperty(p => p.Contact).ComplexProperty(c => c.ContactType);
            });
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexTypes_JsonDuplicateNames : AuditDbContext
    {
        public class Loan
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string LoanType { get; set; }
            [Required]
            public required LoanData LoanData { get; set; }
        }

        public record LoanData
        {
            public string LoanType { get; init; }
            [Required]
            public required BorrowerInfo PrimaryBorrower { get; init; }
            [Required]
            public required BorrowerInfo CoBorrower1 { get; init; }
        }

        public record BorrowerInfo
        {
            public string Email { get; init; }
        }

        public DbSet<Loan> Loans { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(nameof(Context_ComplexTypes_JsonDuplicateNames));
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Loan>().ComplexProperty(e => e.LoanData, loanData =>
            {
                loanData.ToJson();
                loanData.ComplexProperty(e => e.PrimaryBorrower);
                loanData.ComplexProperty(e => e.CoBorrower1);
            });
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexTypes_JsonCustomNames : AuditDbContext
    {
        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            [Required]
            public required Address Address { get; set; }
            [Required]
            public required Contact Contact { get; set; }
            public List<Phone> Phones { get; set; }
        }

        public record Address
        {
            public string Street { get; init; }
            [Required]
            public required Country Country { get; init; }
        }

        public record Country
        {
            public string Name { get; init; }
            public string Code { get; init; }
            [Required]
            public required CountryInfo CountryInfo { get; init; }
        }

        public record CountryInfo
        {
            public string Info { get; init; }
        }

        public record Contact
        {
            public int Number { get; init; }
            [Required]
            public required ContactType ContactType { get; init; }
        }

        public record ContactType
        {
            public int Type { get; init; }
            public string Description { get; init; }
        }

        public record Phone
        {
            public int Id { get; init; }
            public string Number { get; init; }
            public PhoneType PhoneType { get; init; }
        }

        public record PhoneType
        {
            public int Id { get; init; }
            public string Description { get; init; }
        }

        public DbSet<Person> People { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(nameof(Context_ComplexTypes_JsonCustomNames));
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>(e =>
            {
                e.Property(p => p.Id).HasColumnName("id");

                e.ComplexProperty(p => p.Address, a =>
                {
                    a.ToJson("address");
                    a.ComplexProperty(x => x.Country, c =>
                    {
                        c.HasJsonPropertyName("country");
                        c.Property(x => x.Code).HasJsonPropertyName("code");
                    });
                });
                e.ComplexProperty(p => p.Contact).ComplexProperty(c => c.ContactType);
                e.ComplexCollection(p => p.Phones, p => p.ToJson("phones"));
            });
        }
    }
#endif
    
#if EF_CORE_7_OR_GREATER
    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_OwnedEntity_ToJson : AuditDbContext
    {
        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            public Address Address { get; set; }
        }
        public class Address
        {
            public string City { get; set; }
            public string Street { get; set; }
        }

        public DbSet<Person> People { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseInMemoryDatabase(nameof(Context_OwnedEntity_ToJson)).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>().OwnsOne(e => e.Address, b => b.ToJson());
        }
    }
#endif

#if EF_CORE_5_OR_GREATER
    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_OwnedEntity : AuditDbContext
    {
        public class Department
        {
            public Address Address { get; set; }
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
        }
        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            public Address Address { get; set; }
        }
        public class Address
        {
            public string City { get; set; }
            public string Street { get; set; }
        }

        public DbSet<Department> Departments { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseInMemoryDatabase("EFProviders.InMemory").UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Department>().OwnsOne(x => x.Address);
            modelBuilder.Entity<Person>().OwnsOne(x => x.Address);
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ManyToMany : AuditDbContext
    {
        public class Person
        {
            public virtual ICollection<Department> Departments { get; set; }
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
        }
        public class Department
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            public virtual ICollection<Person> Persons { get; set; }
        }

        public DbSet<Department> Departments { get; set; }

        public DbSet<Person> Persons { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseSqlServer(TestHelper.GetConnectionString("EFProviders.InMemory")).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>().HasMany<Department>(x => x.Departments).WithMany(x => x.Persons);
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class OwnedSingleMultiple_Context : AuditDbContext
    {
        public class Department
        {
            public Address Address { get; set; }
            public int Id { get; set; }
            public string Name { get; set; }
        }
        public class Person
        {
            public List<Address> Addresses { get; set; }
            public int Id { get; set; }
            public string Name { get; set; }
        }

        public class Address
        {
            public string City { get; set; }
            public string Street { get; set; }
        }

        public DbSet<Department> Departments { get; set; }
        public DbSet<Person> Persons { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder
            .UseInMemoryDatabase("testing-db");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>().OwnsMany(x => x.Addresses);
            modelBuilder.Entity<Department>().OwnsOne(x => x.Address);
        }
    }
#endif

#if EF_CORE_10_OR_GREATER
    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexNestedCollection : AuditDbContext
    {
        private readonly string _dbName;

        public Context_ComplexNestedCollection(string dbName)
        {
            _dbName = dbName;
        }

        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            [Required]
            public required Address Address { get; set; }
        }

        public record Address
        {
            public string Street { get; init; }
            public List<Tag> Tags { get; init; }
        }

        public record Tag
        {
            public string Label { get; init; }
        }

        public DbSet<Person> People { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(_dbName);
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>(e =>
            {
                e.ComplexProperty(p => p.Address, a =>
                {
                    a.ToJson("address");
                    a.ComplexCollection(x => x.Tags, t => t.Property(x => x.Label).IsRequired());
                });
            });
        }
    }

    [AuditDbContext(IncludeEntityObjects = true)]
    public class Context_ComplexCollections : AuditDbContext
    {
        private string _dbName;

        public Context_ComplexCollections(string dbName)
        {
            _dbName = dbName;
        }

        public class Person
        {
            [DatabaseGenerated(DatabaseGeneratedOption.None)]
            public int Id { get; set; }
            public string Name { get; set; }
            public List<ComplexItem> Complexes { get; set; }
        }

        public record ComplexItem
        {
            public string Title { get; init; }
        }

        public DbSet<Person> People { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                var cnnString = TestHelper.GetConnectionString(_dbName);
                optionsBuilder.UseSqlServer(cnnString).UseLazyLoadingProxies();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>().ComplexCollection(e => e.Complexes, c =>
            {
                c.ToJson();
                c.Property(x => x.Title).IsRequired();
            });
        }
    }

    public class Context_ComplexCollectionMemberFilter : AuditDbContext
    {
        public class Credential
        {
            public string Name { get; set; }
            public string Secret { get; set; }
        }

        public class User
        {
            public int Id { get; set; }
            public List<Credential> Credentials { get; set; } = new();
        }

        private readonly string _dbName;

        public Context_ComplexCollectionMemberFilter(string dbName)
        {
            _dbName = dbName;
        }

        public DbSet<User> Users { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseSqlServer(TestHelper.GetConnectionString(_dbName));
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>().Property(x => x.Id).ValueGeneratedNever();
            modelBuilder.Entity<User>().ComplexCollection(u => u.Credentials, b => b.ToJson());
        }
    }
#endif
}
