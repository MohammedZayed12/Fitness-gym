using AutoMapper;
using GymManagment.Busniess.Entitys;
using GymManagment.Busniess.InterfaceRepository;
using GymManagment.Busniess.ResultPattern;
using GymManagment.Busniess.ViewModel.BookingViewModel;
using GymManagment.Busniess.ViewModel.MemberShipViewModel;
using GymManagment.Busniess.ViewModel.SessionViewModel;

namespace GymManagment.Busniess.Services.BookingService
{
    public class BookingService : IBookingService
    {
        private readonly IunitOfWork _IUNOF;
        public readonly IMapper _mapper;
        public BookingService(IunitOfWork iUNOF,IMapper mapper)
        {
            _IUNOF = iUNOF;
            _mapper = mapper;
        }

        public async Task<ResultPattern<bool>> CanselBooking(int memberid, int sessionid, CancellationToken ct)
        {
            if (memberid <= 0 || sessionid <= 0)
            {
                return ResultPattern<bool>.Validation("Invalid member ID or session ID.");
            }

            var bookingRepository = _IUNOF.GetRepositorys<Booking>();
            var booking = await bookingRepository.FristorDefault(
                b => b.MemberId == memberid && b.SessionId == sessionid,
                ct);

            if (booking is null)
            {
                return ResultPattern<bool>.NotFound("Booking not found.");
            }

            var session = await _IUNOF.GetRepositorys<Session>().GetById(sessionid, ct);
            if (session is null)
            {
                return ResultPattern<bool>.NotFound("Session not found.");
            }

            if (session.StartDate <= DateTime.Now)
            {
                return ResultPattern<bool>.Validation("You can only cancel a session that has not started yet.");
            }

            bookingRepository.Delete(booking);
            await bookingRepository.Savechanges(ct);
            return ResultPattern<bool>.Ok(true);
        }

        public async Task<ResultPattern<bool>> CreateBooking(CreateBookingViewModel bookingModel,CancellationToken ct)
        {
            // 1. Validate the provided IDs.
            if (bookingModel.Sessionid <= 0 || bookingModel.memberid <= 0)
            {
                return ResultPattern<bool>.Validation(
                    "Invalid member ID or session ID.");
            }

            // 2. Find the member.
            var member = await _IUNOF
                .GetRepositorys<Member>()
                .GetById(bookingModel.memberid, ct);

            if (member is null)
            {
                return ResultPattern<bool>.NotFound(
                    "Member not found.");
            }

            // 3. Find the session.
            var session = await _IUNOF
                .GetRepositorys<Session>()
                .GetById(bookingModel.Sessionid, ct);

            if (session is null)
            {
                return ResultPattern<bool>.NotFound(
                    "Session not found.");
            }

            // 4. Only allow booking future sessions.
            if (session.StartDate <= DateTime.Now)
            {
                return ResultPattern<bool>.Validation(
                    "You can only book a session that has not started yet.");
            }

            // 5. Check whether the member has already booked this session.
            var bookingRepository = _IUNOF.GetRepositorys<Booking>();

            var alreadyBooked = await bookingRepository.Exsits(
                b => b.MemberId == bookingModel.memberid &&
                     b.SessionId == bookingModel.Sessionid,
                ct);

            if (alreadyBooked)
            {
                return ResultPattern<bool>.Fail(
                    "This member has already booked this session.");
            }

            // 6. Check available capacity.
            var bookedCount = await _IUNOF.Isession.GetCountOfBooked(
                bookingModel.Sessionid,
                ct);

            if (bookedCount >= session.Capacity)
            {
                return ResultPattern<bool>.Validation(
                    "This session is fully booked.");
            }

            // 7. Create the booking.
            var booking = new Booking
            {
                MemberId = bookingModel.memberid,
                SessionId = bookingModel.Sessionid,
                Date = session.StartDate,
                IsAttended = false,
                CreatedAt = DateTime.Now
            };

            // 8. Add the booking to the repository.
            var added = await bookingRepository.AddAsync(booking);

            if (!added)
            {
                return ResultPattern<bool>.Fail(
                    "Failed to create the booking.");
            }

            // 9. Save changes.
            await bookingRepository.Savechanges(ct);

            return ResultPattern<bool>.Ok(true);
        }

        public async Task<IEnumerable<SessionViewModel>> GetAllSession(CancellationToken ct)
        {
            var bookings = await _IUNOF.Isession.GetAllSessionWithTrainerAndCategory(ct);
            var UpcommingSession = bookings.Where(b => b.EndDate > DateTime.Now);
            if (!UpcommingSession.Any()) return [];
            var map = _mapper.Map<IEnumerable<SessionViewModel>>(UpcommingSession);
            foreach(var session in map)
            {
                var bookedCount = await _IUNOF.Isession.GetCountOfBooked(session.Id, ct);
                session.AvailableSlots = Math.Max(0, session.Capacity - bookedCount);
            }
            return map;
        }

        public async Task<IEnumerable<MemberSelectListViewModel>> GetMemberForDropDownList(int sessionid, CancellationToken ct)
        {
            var bookedMemberIds = (await _IUNOF.bookingRepository.GetSessionsbyidAsync(sessionid, ct))
                .Select(b => b.MemberId)
                .ToHashSet();

            var members = await _IUNOF.GetRepositorys<Member>().GetAllAsync(ct);
            return members
                .Where(m => !bookedMemberIds.Contains(m.Id))
                .Select(m => new MemberSelectListViewModel
                {
                    Id = m.Id,
                    Name = m.Name
                })
                .ToList();
        }

        public async Task<IEnumerable<MemberForSessionViewModel>> GetMemberForSessionUpComingById(int SessionId, CancellationToken ct)
        {
            var now = DateTime.Now;
            var bookings = await _IUNOF.bookingRepository.GetSessionsbyidAsync(SessionId, ct);
            return MapMembers(bookings.Where(b => b.Session is not null && b.Session.StartDate > now));
        }

        public async Task<IEnumerable<MemberForSessionViewModel>> GetMemberForSessionOnGoingById(int SessionId, CancellationToken ct)
        {
            var now = DateTime.Now;
            var bookings = await _IUNOF.bookingRepository.GetSessionsbyidAsync(SessionId, ct);
            return MapMembers(bookings.Where(b =>
                b.Session is not null &&
                b.Session.StartDate <= now &&
                b.Session.EndDate >= now));
        }

        public async Task<ResultPattern<bool>> Isattend(int memberid, int sessionid, CancellationToken ct)
        {
            if (memberid <= 0 || sessionid <= 0)
            {
                return ResultPattern<bool>.Validation("Invalid member ID or session ID.");
            }

            var booking = await _IUNOF.GetRepositorys<Booking>().FristorDefault(
                b => b.MemberId == memberid && b.SessionId == sessionid,
                ct);

            if (booking is null)
            {
                return ResultPattern<bool>.NotFound("Booking not found.");
            }

            if (booking.IsAttended)
            {
                return ResultPattern<bool>.Ok(true);
            }

            var session = await _IUNOF.GetRepositorys<Session>().GetById(sessionid, ct);
            if (session is null)
            {
                return ResultPattern<bool>.NotFound("Session not found.");
            }

            var now = DateTime.Now;
            if (now < session.StartDate.AddMinutes(-10) || now > session.EndDate)
            {
                return ResultPattern<bool>.Validation("Attendance can only be marked while the session is running.");
            }

            booking.IsAttended = true;
            booking.UpdatedAt = now;
            var saved = await _IUNOF.GetRepositorys<Booking>().Updated(booking);
            return saved
                ? ResultPattern<bool>.Ok(true)
                : ResultPattern<bool>.Fail("Failed to mark attendance.");
        }

        private static List<MemberForSessionViewModel> MapMembers(IEnumerable<Booking> bookings)
        {
            return bookings.Select(b => new MemberForSessionViewModel
            {
                memberid = b.MemberId,
                sessionid = b.SessionId,
                membername = b.Member.Name,
                BookingDataTime = b.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                Isattended = b.IsAttended
            }).ToList();
        }
    }
}
