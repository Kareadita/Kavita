using Kavita.API.Repositories;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Email;
using Kavita.Models.Mappers;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kavita.Database.Repositories;

public class EmailHistoryRepository(DataContext context) : IEmailHistoryRepository
{
    public async Task<IList<EmailHistoryDto>> GetEmailDtos(UserParams userParams, CancellationToken ct = default)
    {
        return await context.EmailHistory
            .OrderByDescending(h => h.SendDate)
            .Select(DeviceMapper.ToEmailHistoryDtoExpression())
            .ToListAsync(ct);
    }
}
