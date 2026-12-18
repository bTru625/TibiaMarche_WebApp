using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Email;
using TibiaMarche_WebApp.Services.ExchangeRates;
using TibiaMarche_WebApp.Services.Firebase;
using TibiaMarche_WebApp.Services.Payments;
using TibiaMarche_WebApp.Services.TibiaData;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Everything about orders except the real payment: checkout, cancel, "payment confirmed", delivery and
    /// expiry. Used by the website pages, the Android API (OrdersApiController) and OrderExpiryService.
    ///
    /// The life of an order and its items:
    ///   Checkout       order PendingPayment (15 minutes to pay)   items Available -> In_Cart (reservedBy, orderId)
    ///   Cancel/expire  order Cancelled                            items In_Cart -> Available (reservedBy, orderId removed)
    ///   MarkPaid       order Paid                                 items In_Cart -> Sold, removed from the buyer's cart
    ///   MarkDelivered  order Delivered                            items Sold -> Delivered (deliverTo = the character)
    ///
    /// SECURITY: the callers pass the uid of the signed-in user (cookie or Firebase token), never one from a form.
    /// Prices always come from items/ in the database, never from the client.
    ///
    /// Every change to an item or an order is a conditional write (ItemRepository.UpdateAsync /
    /// OrderRepository.UpdateAsync), so two people can never change the same thing at the same moment.
    ///
    /// STRIPE: Brett's payment code only has to call <see cref="MarkPaidAsync"/> when Stripe confirms a payment.
    /// See docs/STRIPE_HANDOFF.md.
    /// </summary>
    public class OrderService
    {
        /// <summary>How long the buyer has to pay before the order is cancelled and the items go back to the store.</summary>
        public static readonly TimeSpan PaymentTime = TimeSpan.FromMinutes(15);

        public const string ExpiredReason = "Payment time ran out";

        // Tibia character names: 2 to 29 characters, letters, spaces, apostrophes and hyphens, starting with a letter.
        private static readonly Regex CharacterNameRule = new(@"^[A-Za-z][A-Za-z '\-]{1,28}$");

        private readonly OrderRepository _orders;
        private readonly ItemRepository _items;
        private readonly RealtimeDatabaseClient _db;
        private readonly ExchangeRateService _rates;
        private readonly TibiaDataClient _tibiaData;
        private readonly IEmailService _email;
        private readonly PaymentService _payments;
        private readonly ILogger<OrderService> _logger;

        public OrderService(
            OrderRepository orders,
            ItemRepository items,
            RealtimeDatabaseClient db,
            ExchangeRateService rates,
            TibiaDataClient tibiaData,
            IEmailService email,
            PaymentService payments,
            ILogger<OrderService> logger)
        {
            _orders = orders;
            _items = items;
            _db = db;
            _rates = rates;
            _tibiaData = tibiaData;
            _email = email;
            _payments = payments;
            _logger = logger;
        }

        // ===================== Checkout =====================

        /// <summary>
        /// Turns the buyer's chosen items into an order waiting for payment, and reserves the items.
        /// Nothing is reserved when anything is wrong; the result says what (and the HTTP-like Kind).
        /// </summary>
        /// <param name="characters">Server name -> character name. Exactly one per server in the order.</param>
        public async Task<CheckoutResult> CheckoutAsync(string buyerUid, string buyerEmail, IEnumerable<int> itemKeys,
            IDictionary<string, string>? characters, Currency currency, CancellationToken ct = default)
        {
            List<int> keys = itemKeys.Distinct().ToList();
            if (keys.Count == 0)
            {
                return CheckoutResult.Fail(CheckoutProblem.BadRequest, "Your cart is empty.");
            }

            // 1. Every item must exist and be Available. The others are taken out of the buyer's cart.
            Dictionary<int, ItemRecord> all = (await _items.GetAllAsync(ct)).ToDictionary(i => i.Id);
            var chosen = new List<ItemRecord>();
            var unavailable = new List<string>();
            foreach (int key in keys)
            {
                if (all.TryGetValue(key, out ItemRecord? item) && item.Status == Status.Available)
                {
                    chosen.Add(item);
                }
                else
                {
                    unavailable.Add(item?.Name ?? "An item");
                    await RemoveFromCartAsync(buyerUid, key, ct);
                }
            }
            if (unavailable.Count > 0)
            {
                return CheckoutResult.Unavailable(unavailable);
            }

            // 2. One valid character name per server in the order.
            var characterErrors = new Dictionary<string, string>();
            var orderCharacters = new Dictionary<string, string>();
            foreach (string server in chosen.Select(i => i.Server).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string name = CleanName(FindByServer(characters, server));
                if (name.Length == 0)
                {
                    characterErrors[server] = $"Enter your character name on {server}.";
                }
                else if (!CharacterNameRule.IsMatch(name))
                {
                    characterErrors[server] = "A character name has 2 to 29 letters, spaces, apostrophes or hyphens.";
                }
                else
                {
                    orderCharacters[server] = name;
                }
            }

            // 3. Ask TibiaData whether each character exists and lives on that server.
            foreach (KeyValuePair<string, string> pair in orderCharacters.ToList())
            {
                string server = pair.Key;
                CharacterCheck check = await _tibiaData.CheckCharacterAsync(pair.Value, ct);
                if (check.Result == CharacterLookup.NotFound)
                {
                    characterErrors[server] = $"Character {pair.Value} was not found";
                }
                else if (check.Result == CharacterLookup.Found)
                {
                    if (!string.Equals(check.World, server, StringComparison.OrdinalIgnoreCase))
                    {
                        characterErrors[server] = $"{check.Name} is on {check.World}, not {server}";
                    }
                    else
                    {
                        orderCharacters[server] = check.Name!;   // Tibia's own spelling of the name
                    }
                }
                else
                {
                    _logger.LogWarning("Checkout: TibiaData unreachable, accepting character {Name} on {Server} without checking.", pair.Value, server);
                }
            }
            if (characterErrors.Count > 0)
            {
                return CheckoutResult.Characters(characterErrors);
            }

            // 4. Totals, worked out here from the database prices (never from the client).
            if (currency != Currency.CAD && (!_rates.IsReady || !currency.HasRate()))
            {
                return CheckoutResult.Fail(CheckoutProblem.BadRequest, $"Prices in {currency} are not available right now. Choose CAD in your account or try again later.");
            }
            double totalCad = Math.Round(chosen.Sum(i => i.Price), 2);
            double rate = _rates.GetRate(Currency.CAD, currency);
            double total = Math.Round(totalCad * rate, 2);

            // 5. Save the order first (PendingPayment), so every reserved item always points at an existing order.
            long now = NowMs();
            var order = new OrderRecord
            {
                BuyerId = buyerUid,
                BuyerEmail = buyerEmail,
                Status = OrderStatus.PendingPayment,
                CreatedAt = now,
                ExpiresAt = now + (long)PaymentTime.TotalMilliseconds,
                Currency = currency.ToString(),
                ExchangeRate = rate,
                TotalCad = totalCad,
                Total = total,
                Characters = orderCharacters,
                Items = chosen.ToDictionary(
                    i => i.Id.ToString(),
                    i => new OrderItemRecord { Name = i.Name, Img = i.Img, Server = i.Server, Price = i.Price })
            };
            if (!await _orders.CreateAsync(order, ct))
            {
                return CheckoutResult.Fail(CheckoutProblem.Conflict, "Could not create the order. Please try again.");
            }

            // 6. Reserve each item: Available -> In_Cart, only if it is still Available at the same price.
            var reserved = new List<int>();
            foreach (ItemRecord item in chosen)
            {
                double expectedPrice = item.Price;
                string? problem = null;
                RepoResult result = await _items.UpdateAsync(item.Id, current =>
                {
                    if (current.Status != Status.Available)
                    {
                        problem = "gone";
                        return $"{current.Name} was just bought by someone else.";
                    }
                    if (current.Price != expectedPrice)
                    {
                        problem = "price";
                        return $"The price of {current.Name} just changed. Please check your cart again.";
                    }
                    current.Status = Status.In_Cart;
                    current.ReservedBy = buyerUid;
                    current.OrderId = order.OrderId;
                    return null;
                }, "Reserved.", ct);

                if (!result.Ok)
                {
                    // Undo: release what was reserved, then remove the order (nobody else knows about it yet).
                    foreach (int id in reserved)
                    {
                        await ReleaseItemAsync(id, order.OrderId, ct);
                    }
                    await _orders.DeleteAsync(order.OrderId, ct);

                    if (problem == "gone" || result.Message == "That item no longer exists.")
                    {
                        await RemoveFromCartAsync(buyerUid, item.Id, ct);
                        return CheckoutResult.Unavailable(new List<string> { item.Name });
                    }
                    return CheckoutResult.Fail(CheckoutProblem.Conflict, result.Message);
                }
                reserved.Add(item.Id);
            }

            _logger.LogInformation("Order {OrderId} created for buyer {Uid}: {Count} items, {Total} {Currency}.",
                order.OrderId, buyerUid, chosen.Count, total, currency);
            return CheckoutResult.Success(order);
        }

        // ===================== Cancel =====================

        /// <summary>
        /// Cancels the buyer's own order while it is waiting for payment. Its items go back to Available.
        /// </summary>
        public async Task<RepoResult> CancelAsync(int orderId, string buyerUid, string reason, CancellationToken ct = default)
        {
            OrderRecord? cancelled = null;
            RepoResult result = await _orders.UpdateAsync(orderId, order =>
            {
                if (order.BuyerId != buyerUid)
                {
                    return "That order was not found.";   // not theirs: same answer as a missing order
                }
                if (order.Status != OrderStatus.PendingPayment)
                {
                    return $"This order can no longer be cancelled (it is {order.Status.DisplayName().ToLowerInvariant()}).";
                }
                order.Status = OrderStatus.Cancelled;
                order.CancelledAt = NowMs();
                order.CancelReason = reason;
                cancelled = order;
                return null;
            }, "Order cancelled.", ct);

            // The order is Cancelled now, so a late payment can no longer turn it into Paid: release the items.
            if (result.Ok && cancelled != null)
            {
                foreach (string key in cancelled.Items.Keys)
                {
                    if (int.TryParse(key, out int itemId))
                    {
                        await ReleaseItemAsync(itemId, orderId, ct);
                    }
                }
                // W19: also cancel the Stripe PaymentIntent, so a payment form left open in another tab cannot be paid.
                await _payments.CancelIntentAsync(cancelled.PaymentIntentId, ct);
                _logger.LogInformation("Order {OrderId} cancelled: {Reason}.", orderId, reason);
            }
            return result;
        }

        // ===================== Payment confirmed (Stripe) =====================

        /// <summary>
        /// STRIPE: BRETT CALLS THIS WHEN STRIPE CONFIRMS A PAYMENT (ideally from the Stripe webhook), with the
        /// PaymentIntent id. Until then the "Simulate payment (test)" button calls it in Development.
        ///
        /// - Only for a PendingPayment order. Calling it twice with the same paymentId is harmless.
        /// - In time and every item still reserved for this order: items -> Sold, order -> Paid, the items leave
        ///   the buyer's cart and every admin gets a "New sale" email.
        /// - Too late, or an item is no longer reserved: order -> PaymentProblem (the admin must refund), logged.
        /// </summary>
        public async Task<RepoResult> MarkPaidAsync(int orderId, string paymentId, CancellationToken ct = default)
        {
            OrderRecord? order = await _orders.GetAsync(orderId, ct);
            if (order == null)
            {
                return new RepoResult(false, "That order was not found.");
            }
            if (order.Status == OrderStatus.Paid && order.PaymentId == paymentId)
            {
                return new RepoResult(true, "This payment was already recorded.");
            }

            // Money arrived for an order that was already cancelled (by the buyer or by the expiry job): refund.
            if (order.Status == OrderStatus.Cancelled)
            {
                return await PaymentProblemAsync(order, paymentId, "the payment arrived for a cancelled order", ct);
            }
            // Paid with another payment, Delivered or already PaymentProblem: leave the order alone, but log it.
            if (order.Status != OrderStatus.PendingPayment)
            {
                _logger.LogError("PAYMENT PROBLEM: payment {PaymentId} arrived for order {OrderId}, which is already {Status}. The admin must refund it.",
                    paymentId, orderId, order.Status);
                return new RepoResult(false, $"This order is {order.Status.DisplayName().ToLowerInvariant()}, so it cannot be paid.");
            }
            // Too late: the 15 minutes ran out (even if the expiry job has not cancelled it yet).
            long now = NowMs();
            if (now > order.ExpiresAt)
            {
                return await PaymentProblemAsync(order, paymentId, "the payment arrived after the payment time ran out", ct);
            }

            // Every item must still be In_Cart for THIS order.
            foreach (string key in order.Items.Keys)
            {
                ItemRecord? item = int.TryParse(key, out int itemId) ? await _items.GetAsync(itemId, ct) : null;
                if (item == null || item.Status != Status.In_Cart || item.OrderId != orderId)
                {
                    return await PaymentProblemAsync(order, paymentId, $"item {key} is no longer reserved for this order", ct);
                }
            }

            // Lock the order as Paid first: from now on Cancel and the expiry job leave it alone.
            RepoResult paid = await _orders.UpdateAsync(orderId, current =>
            {
                if (current.Status != OrderStatus.PendingPayment)
                {
                    return "changed";
                }
                current.Status = OrderStatus.Paid;
                current.PaidAt = now;
                current.PaymentId = paymentId;
                return null;
            }, "Payment received.", ct);

            if (!paid.Ok)
            {
                // It was cancelled (or expired) in the same instant: the money must go back.
                OrderRecord? latest = await _orders.GetAsync(orderId, ct);
                return latest == null
                    ? new RepoResult(false, "That order was not found.")
                    : await PaymentProblemAsync(latest, paymentId, "the order was cancelled while the payment was being confirmed", ct);
            }

            // Items In_Cart -> Sold (they stay linked to the order through orderId).
            foreach (string key in order.Items.Keys)
            {
                if (!int.TryParse(key, out int itemId))
                {
                    continue;
                }
                RepoResult sold = await _items.UpdateAsync(itemId, item =>
                {
                    if (item.Status != Status.In_Cart || item.OrderId != orderId)
                    {
                        return "not reserved for this order";
                    }
                    item.Status = Status.Sold;
                    return null;
                }, "Sold.", ct);
                if (!sold.Ok)
                {
                    _logger.LogError("Order {OrderId} is paid but item {ItemId} could not be marked Sold: {Message}", orderId, itemId, sold.Message);
                }
                await RemoveFromCartAsync(order.BuyerId, itemId, ct);
            }

            _logger.LogInformation("Order {OrderId} paid ({PaymentId}).", orderId, paymentId);
            await EmailAdminsAsync(order, ct);
            return new RepoResult(true, "Payment received. Your items will be delivered soon.");
        }

        /// <summary>Order -> PaymentProblem (money taken but the sale cannot happen) and release what it still holds.</summary>
        private async Task<RepoResult> PaymentProblemAsync(OrderRecord order, string paymentId, string why, CancellationToken ct)
        {
            await _orders.UpdateAsync(order.OrderId, current =>
            {
                if (current.Status != OrderStatus.PendingPayment && current.Status != OrderStatus.Cancelled)
                {
                    return "not waiting for payment";   // already Paid / Delivered / PaymentProblem: leave it
                }
                current.Status = OrderStatus.PaymentProblem;
                current.PaidAt = NowMs();
                current.PaymentId = paymentId;
                return null;
            }, "Payment problem.", ct);

            foreach (string key in order.Items.Keys)
            {
                if (int.TryParse(key, out int itemId))
                {
                    await ReleaseItemAsync(itemId, order.OrderId, ct);
                }
            }

            _logger.LogError("PAYMENT PROBLEM on order {OrderId} ({PaymentId}): {Why}. The admin must refund it.", order.OrderId, paymentId, why);
            return new RepoResult(false, "The payment arrived but the order could not be completed. The admin will refund it.");
        }

        // ===================== Delivery =====================

        /// <summary>Admin: a Paid order was handed over in the game. Order -> Delivered, each item -> Delivered.</summary>
        public async Task<RepoResult> MarkDeliveredAsync(int orderId, string adminUid, CancellationToken ct = default)
        {
            OrderRecord? delivered = null;
            RepoResult result = await _orders.UpdateAsync(orderId, order =>
            {
                if (order.Status != OrderStatus.Paid)
                {
                    return $"Only a paid order can be marked delivered (this one is {order.Status.DisplayName().ToLowerInvariant()}).";
                }
                order.Status = OrderStatus.Delivered;
                order.DeliveredAt = NowMs();
                order.DeliveredBy = adminUid;
                foreach (OrderItemRecord item in order.Items.Values)
                {
                    item.DeliverTo = FindByServer(order.Characters, item.Server);
                }
                delivered = order;
                return null;
            }, $"Order #{orderId} marked delivered.", ct);

            if (result.Ok && delivered != null)
            {
                foreach (KeyValuePair<string, OrderItemRecord> pair in delivered.Items)
                {
                    if (!int.TryParse(pair.Key, out int itemId))
                    {
                        continue;
                    }
                    RepoResult done = await _items.UpdateAsync(itemId, item =>
                    {
                        if (item.Status != Status.Sold || item.OrderId != orderId)
                        {
                            return "not sold in this order";
                        }
                        item.Status = Status.Delivered;
                        item.DeliverTo = pair.Value.DeliverTo;
                        return null;
                    }, "Delivered.", ct);
                    if (!done.Ok)
                    {
                        _logger.LogError("Order {OrderId} delivered but item {ItemId} could not be updated: {Message}", orderId, itemId, done.Message);
                    }
                }
            }
            return result;
        }

        // ===================== Expiry (OrderExpiryService, every minute) =====================

        /// <summary>
        /// Cancels every PendingPayment order whose time ran out. Also tidies up: an item still In_Cart for an order
        /// that is cancelled or gone (for example the server stopped half-way through a cancel) goes back to Available.
        /// Returns how many orders were cancelled.
        /// </summary>
        public async Task<int> ExpireOldOrdersAsync(CancellationToken ct = default)
        {
            List<OrderRecord> orders = await _orders.GetAllAsync(ct);
            long now = NowMs();
            int expired = 0;

            foreach (OrderRecord order in orders.Where(o => o.Status == OrderStatus.PendingPayment && o.ExpiresAt < now))
            {
                RepoResult result = await CancelAsync(order.OrderId, order.BuyerId, ExpiredReason, ct);
                if (result.Ok)
                {
                    expired++;
                }
            }

            // Tidy-up of stuck reservations.
            Dictionary<int, OrderRecord> byId = orders.ToDictionary(o => o.OrderId);
            foreach (ItemRecord item in await _items.GetAllAsync(ct))
            {
                if (item.Status != Status.In_Cart || item.OrderId == null)
                {
                    continue;
                }
                bool orderGone = !byId.TryGetValue(item.OrderId.Value, out OrderRecord? owner);
                if (orderGone || owner!.Status == OrderStatus.Cancelled)
                {
                    _logger.LogWarning("Releasing item {ItemId}: still reserved for order {OrderId}, which is cancelled or gone.", item.Id, item.OrderId);
                    await ReleaseItemAsync(item.Id, item.OrderId.Value, ct);
                }
            }
            return expired;
        }

        // ===================== Helpers =====================

        /// <summary>In_Cart for this order -> Available, without reservedBy / orderId. Does nothing otherwise.</summary>
        private async Task ReleaseItemAsync(int itemId, int orderId, CancellationToken ct)
        {
            await _items.UpdateAsync(itemId, item =>
            {
                if (item.Status != Status.In_Cart || item.OrderId != orderId)
                {
                    return "not reserved for this order";   // nothing to do
                }
                item.Status = Status.Available;
                item.ReservedBy = null;   // null = not written, so the fields disappear from the item
                item.OrderId = null;
                return null;
            }, "Released.", ct);
        }

        /// <summary>Deletes users/{uid}/cart/{itemId}. Never throws (the cart is only a convenience).</summary>
        private async Task RemoveFromCartAsync(string uid, int itemId, CancellationToken ct)
        {
            try
            {
                await _db.DeleteAsync($"users/{uid}/cart/{itemId}", ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Could not remove item {ItemId} from the cart of {Uid}.", itemId, uid);
            }
        }

        /// <summary>Emails every admin (users with role ADMIN) about a new sale. Best effort: failures are only logged.</summary>
        private async Task EmailAdminsAsync(OrderRecord order, CancellationToken ct)
        {
            if (!_email.IsConfigured)
            {
                _logger.LogWarning("Sale email for order {OrderId} not sent: Email:Username and Email:Password are not set.", order.OrderId);
                return;
            }

            try
            {
                List<string> admins = await GetAdminEmailsAsync(ct);
                string subject = $"New sale #{order.OrderId}";
                string body = BuildSaleEmail(order);
                foreach (string address in admins)
                {
                    try
                    {
                        await _email.SendAsync(address, subject, body, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Could not email {Address} about order {OrderId}.", address, order.OrderId);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException)
            {
                _logger.LogError(ex, "Could not look up the admins to email about order {OrderId}.", order.OrderId);
            }
        }

        /// <summary>The email of every users/{uid} whose role is ADMIN.</summary>
        private async Task<List<string>> GetAdminEmailsAsync(CancellationToken ct)
        {
            JsonElement users = await _db.GetAsync<JsonElement>("users", ct);
            var emails = new List<string>();
            if (users.ValueKind != JsonValueKind.Object)
            {
                return emails;
            }
            foreach (JsonProperty user in users.EnumerateObject())
            {
                if (user.Value.ValueKind == JsonValueKind.Object
                    && user.Value.TryGetProperty("role", out JsonElement role) && role.GetString() == Roles.Admin
                    && user.Value.TryGetProperty("email", out JsonElement email) && !string.IsNullOrWhiteSpace(email.GetString()))
                {
                    emails.Add(email.GetString()!);
                }
            }
            return emails.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string BuildSaleEmail(OrderRecord order)
        {
            var body = new StringBuilder();
            body.AppendLine($"New sale #{order.OrderId} on TibiaMarché. Please deliver it within 1 hour.");
            body.AppendLine();
            body.AppendLine($"Buyer: {order.BuyerEmail}");
            body.AppendLine($"Total: {order.Total:0.00} {order.Currency} ({order.TotalCad:0.00} CAD)");
            body.AppendLine();
            foreach (OrderItemRecord item in order.Items.Values.OrderBy(i => i.Server).ThenBy(i => i.Name))
            {
                body.AppendLine($"- {item.Name} on {item.Server} -> deliver to {FindByServer(order.Characters, item.Server)}");
            }
            body.AppendLine();
            body.AppendLine("Mark it delivered on the Deliveries page once it is handed over.");
            return body.ToString();
        }

        /// <summary>The value for a server name in a server -> name map, ignoring upper/lower case ("" when missing).</summary>
        private static string FindByServer(IDictionary<string, string>? map, string server)
        {
            if (map == null)
            {
                return string.Empty;
            }
            foreach (KeyValuePair<string, string> pair in map)
            {
                if (string.Equals(pair.Key?.Trim(), server, StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value ?? string.Empty;
                }
            }
            return string.Empty;
        }

        /// <summary>Trims and turns double spaces into one ("  Sir   Bubble " -> "Sir Bubble").</summary>
        private static string CleanName(string? name)
        {
            return Regex.Replace(name ?? string.Empty, @"\s+", " ").Trim();
        }

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    /// <summary>What went wrong at checkout, so the API can pick 400 or 409.</summary>
    public enum CheckoutProblem
    {
        None,
        BadRequest,     // 400: wrong input (empty cart, character names, currency)
        Conflict        // 409: the store changed (an item was taken, a price changed)
    }

    /// <summary>The answer of <see cref="OrderService.CheckoutAsync"/>.</summary>
    public class CheckoutResult
    {
        public bool Ok => Order != null;
        public OrderRecord? Order { get; private set; }
        public CheckoutProblem Problem { get; private set; }

        /// <summary>A message for the whole page.</summary>
        public string? Error { get; private set; }

        /// <summary>Names of items that are no longer available (they were removed from the cart).</summary>
        public List<string> UnavailableItems { get; private set; } = new();

        /// <summary>Server name -> problem with the character name for that server.</summary>
        public Dictionary<string, string> CharacterErrors { get; private set; } = new();

        public static CheckoutResult Success(OrderRecord order) => new() { Order = order };

        public static CheckoutResult Fail(CheckoutProblem problem, string error) => new() { Problem = problem, Error = error };

        public static CheckoutResult Unavailable(List<string> names) => new()
        {
            Problem = CheckoutProblem.Conflict,
            UnavailableItems = names,
            Error = names.Count == 1
                ? $"{names[0]} is no longer available and was removed from your cart."
                : $"These items are no longer available and were removed from your cart: {string.Join(", ", names)}."
        };

        public static CheckoutResult Characters(Dictionary<string, string> errors) => new()
        {
            Problem = CheckoutProblem.BadRequest,
            CharacterErrors = errors,
            Error = "Please check the character names."
        };
    }
}
