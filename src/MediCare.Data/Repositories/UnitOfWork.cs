namespace MediCare.Data.Repositories;

public interface IUnitOfWork : IDisposable
{
    IAppointmentRepository Appointments { get; }
    IDoctorRepository Doctors { get; }
    IPatientRepository Patients { get; }
    IMedicalRecordRepository MedicalRecords { get; }
    IGenericRepository<T> Repository<T>() where T : class;   // for entities without a specific repository
    Task<int> CompleteAsync(CancellationToken ct = default);
}

public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _db;
    private IAppointmentRepository? _appointments;
    private IDoctorRepository? _doctors;
    private IPatientRepository? _patients;
    private IMedicalRecordRepository? _records;

    public UnitOfWork(ApplicationDbContext db) => _db = db;

    public IAppointmentRepository Appointments => _appointments ??= new AppointmentRepository(_db);
    public IDoctorRepository Doctors => _doctors ??= new DoctorRepository(_db);
    public IPatientRepository Patients => _patients ??= new PatientRepository(_db);
    public IMedicalRecordRepository MedicalRecords => _records ??= new MedicalRecordRepository(_db);
    public IGenericRepository<T> Repository<T>() where T : class => new GenericRepository<T>(_db);

    public Task<int> CompleteAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
    public void Dispose() { }   // the DbContext lifetime is owned by the DI container
}
