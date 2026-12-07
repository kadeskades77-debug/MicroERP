using System.Text.Json.Serialization;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Ticketing.DTOs;

public class UpdateTicketDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public int? CategoryId { get; set; }
    public TicketPriority? Priority { get; set; }

    private DateTime? _dueOn;

    // =====================================================
    // Presence-aware partial update
    // =====================================================
    // System.Text.Json invokes the setter for a supplied value and for an
    // explicit JSON null, but never for an omitted property. This lets
    // UpdateAsync distinguish "clear" (dueOn: null) from "not supplied"
    // (property omitted), which a plain DateTime? cannot express.
    // Wire shape is unchanged: omitted = preserve, null = clear,
    // value = set.

    [JsonIgnore]
    public bool IsDueOnSet { get; private set; }

    public DateTime? DueOn
    {
        get => _dueOn;
        set
        {
            _dueOn = value;
            IsDueOnSet = true;
        }
    }
}
