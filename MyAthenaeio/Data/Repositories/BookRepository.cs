using Microsoft.EntityFrameworkCore;
using MyAthenaeio.Models.DTOs;
using MyAthenaeio.Models.Entities;
using MyAthenaeio.Models.ViewModels;
using MyAthenaeio.Utils;
using Serilog;

namespace MyAthenaeio.Data.Repositories
{
    public class BookRepository(AppDbContext _context) : Repository<Book>(_context), IBookRepository
    {
        private static readonly ILogger _logger = Log.ForContext<BookRepository>();

        #region Query Methods with Include Options

        public async Task<Book?> GetByIdAsync(int id, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            if (options.ForceReload)
                DetachAll();

            var query = BuildQuery(_dbSet.AsQueryable(), options);
            return await query.FirstOrDefaultAsync(b => b.Id == id);
        }

        public override async Task<List<Book>> GetAllAsync()
        {
            return await GetAllAsync(BookIncludeOptions.Default);
        }

        public async Task<List<Book>> GetAllAsync(BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            if (options.ForceReload)
                DetachAll();

            var query = BuildQuery(_dbSet.AsQueryable(), options);
            return await query.OrderBy(b => b.Title).ToListAsync();
        }

        public override async Task<List<Book>> GetAllAsNoTrackingAsync()
        {
            return await GetAllAsNoTrackingAsync(BookIncludeOptions.Default);
        }

        public async Task<List<Book>> GetAllAsNoTrackingAsync(BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            if (options.ForceReload)
                DetachAll();

            var query = BuildQuery(_dbSet.AsQueryable().AsNoTracking(), options);
            return await query.OrderBy(b => b.Title).ToListAsync();
        }

        public async Task<Book?> GetByISBNAsync(string isbn, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            var query = BuildQuery(_dbSet.AsQueryable(), options);

            isbn = ISBNValidator.CleanISBN(isbn);

            return await query.FirstOrDefaultAsync(book => book.ISBN == isbn);
        }

        public async Task<List<Book>> SearchAsync(string? query = null,
            int? authorId = null,
            int? genreId = null,
            int? tagId = null,
            int? collectionId = null,
            BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Search;

            var booksQuery = BuildQuery(_dbSet.AsQueryable(), options);
            
            // Apply search text if provided
            if (!string.IsNullOrWhiteSpace(query))
            {
                query = query.ToLower();
                booksQuery = booksQuery.Where(b => b.Title.ToLower().Contains(query) ||
                            (b.Subtitle != null && b.Subtitle.ToLower().Contains(query)) ||
                            b.ISBN.Contains(query) ||
                            b.Authors.Any(a => a.Name.ToLower().Contains(query))
                );
            }

            // Apply filters
            if (authorId.HasValue)
            {
                booksQuery = booksQuery.Where(b => b.Authors.Any(a => a.Id == authorId.Value));
            }

            if (genreId.HasValue)
            {
                booksQuery = booksQuery.Where(b => b.Genres.Any(g => g.Id == genreId.Value));
            }

            if (tagId.HasValue)
            {
                booksQuery = booksQuery.Where(b => b.Tags.Any(t => t.Id == tagId.Value));
            }

            if (collectionId.HasValue)
            {
                booksQuery = booksQuery.Where(b => b.Collections.Any(c => c.Id == collectionId.Value));
            }

            return await booksQuery.OrderBy(b => b.Title).ToListAsync();
        }

        public async Task<List<Book>> GetByAuthorAsync(int authorId, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            var query = BuildQuery(_dbSet.AsQueryable(), options);

            return await query
                .Where(book => book.Authors.Any(a => a.Id == authorId))
                .OrderBy(b => b.Title)
                .ToListAsync();
        }

        public async Task<List<Book>> GetByGenreAsync(int genreId, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            var query = BuildQuery(_dbSet.AsQueryable(), options);

            return await query
                .Where(book => book.Genres.Any(g => g.Id == genreId))
                .OrderBy(b => b.Title)
                .ToListAsync();
        }

        public async Task<List<Book>> GetByTagAsync(int tagId, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            var query = BuildQuery(_dbSet.AsQueryable(), options);

            return await query
                .Where(book => book.Tags.Any(t => t.Id == tagId))
                .OrderBy(b => b.Title)
                .ToListAsync();
        }

        public async Task<List<Book>> GetByCollectionAsync(int collectionId, BookIncludeOptions? options = null)
        {
            options ??= BookIncludeOptions.Default;

            var query = BuildQuery(_dbSet.AsQueryable(), options);

            return await query
                .Where(book => book.Collections.Any(c => c.Id == collectionId))
                .OrderBy(b => b.Title)
                .ToListAsync();
        }

        #endregion

        #region Add Methods

        public override async Task<Book> AddAsync(Book book)
        {
            return await AddAsync(book, []);
        }

        public async Task<Book> AddAsync(
            Book book,
            List<AuthorInfo> authorInfos,
            List<int>? genreIds = null,
            List<int>? tagIds = null,
            List<int>? collectionIds = null)
        {
            try
            {
                _logger.Debug("Adding book: {Title}, ISBN: {ISBN}", book.Title, book.ISBN);

                // Check for existing book
                book.ISBN = ISBNValidator.CleanISBN(book.ISBN);

                var existingBook = await _context.Books
                    .FirstOrDefaultAsync(b => b.ISBN == book.ISBN);

                if (existingBook != null)
                {
                    _logger.Warning("Attempted to add duplicate book: {Title} (ISBN: {ISBN}), existing ID: {ExistingId}",
                        book.Title, book.ISBN, existingBook.Id);
                    throw new InvalidOperationException(
                        $"Book already exists: {existingBook.Title} (ID: {existingBook.Id})");
                }

                // Set defaults
                if (book.DateAdded == default)
                    book.DateAdded = DateTime.UtcNow;

                // Handle authors with OpenLibrary keys
                foreach (var authorInfo in authorInfos)
                {
                    Author? author = null;

                    // First try to find by OpenLibrary key (most reliable)
                    if (!string.IsNullOrEmpty(authorInfo.OpenLibraryKey))
                    {
                        author = await _context.Authors
                            .FirstOrDefaultAsync(a => a.OpenLibraryKey == authorInfo.OpenLibraryKey);
                    }

                    // If not found by key, try by name (for backwards compatibility)
                    if (author == null && !string.IsNullOrEmpty(authorInfo.Name))
                    {
                        author = await _context.Authors
                            .FirstOrDefaultAsync(a => a.Name == authorInfo.Name);
                    }

                    // Create new author if not found
                    if (author == null)
                    {
                        author = new Author
                        {
                            Name = authorInfo.Name,
                            OpenLibraryKey = string.IsNullOrEmpty(authorInfo.OpenLibraryKey) ? null : authorInfo.OpenLibraryKey,
                            Bio = authorInfo.Bio
                        };
                        _context.Authors.Add(author);
                        _logger.Debug("Creating new author: {Name} (Key: {Key}, ID: {ID})", author.Name, author.OpenLibraryKey, author.Id);
                    }
                    else
                    {
                        _logger.Debug("Found existing author: {Name} (Id: {Id}, Key: {Key})",
                            author.Name, author.Id, author.OpenLibraryKey);

                        // Update bio if we have new info and didn't have it before
                        if (string.IsNullOrEmpty(author.Bio) && !string.IsNullOrEmpty(authorInfo.Bio))
                        {
                            author.Bio = authorInfo.Bio;
                        }
                    }

                    book.Authors.Add(author);
                }

                // Handle genres
                if (genreIds != null && genreIds.Count != 0)
                {
                    var genres = await _context.Genres
                        .Where(g => genreIds.Contains(g.Id))
                        .ToListAsync();

                    foreach (var genre in genres)
                        book.Genres.Add(genre);

                    _logger.Debug("Added {Count} genres to book: {Title}", genres.Count, book.Title);
                }

                // Handle tags
                if (tagIds != null && tagIds.Count != 0)
                {
                    var tags = await _context.Tags
                        .Where(t => tagIds.Contains(t.Id))
                        .ToListAsync();

                    foreach (var tag in tags)
                        book.Tags.Add(tag);

                    _logger.Debug("Added {Count} tags to book: {Title}", tags.Count, book.Title);
                }

                // Handle collections
                if (collectionIds != null && collectionIds.Count != 0)
                {
                    var collections = await _context.Collections
                        .Where(c => collectionIds.Contains(c.Id))
                        .ToListAsync();

                    foreach (var collection in collections)
                        book.Collections.Add(collection);

                    _logger.Debug("Added {Count} collections to book: {Title}", collections.Count, book.Title);
                }

                _context.Books.Add(book);
                await _context.SaveChangesAsync();

                var firstCopy = new BookCopy
                {
                    BookId = book.Id,
                    CopyNumber = "1",
                    AcquisitionDate = DateTime.Now,
                    IsAvailable = true
                };
                _context.BookCopies.Add(firstCopy);
                await _context.SaveChangesAsync();

                _logger.Debug("Book added successfully: {Title} (ID: {Id}, ISBN: {ISBN})",
                    book.Title, book.Id, book.ISBN);

                return book;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to add book: {Title}, ISBN: {ISBN}", book.Title, book.ISBN);
                throw;
            }
        }

        public async Task AddAuthorAsync(int bookId, int authorId)
        {
            var book = await _context.Books
                .Include(b => b.Authors)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");
            var author = await _context.Authors.FindAsync(authorId) ?? throw new InvalidOperationException("Author not found.");
            if (!book.Authors.Any(a => a.Id == authorId))
            {
                book.Authors.Add(author);
                await _context.SaveChangesAsync();
            }
        }

        public async Task AddGenreAsync(int bookId, int genreId)
        {
            var book = await _context.Books
                .Include(b => b.Genres)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var genre = await _context.Genres.FindAsync(genreId) ?? throw new InvalidOperationException("Genre not found.");
            if (!book.Genres.Any(g => g.Id == genreId))
            {
                book.Genres.Add(genre);
                await _context.SaveChangesAsync();
            }
        }

        public async Task AddTagAsync(int bookId, int tagId)
        {
            var book = await _context.Books
                .Include(b => b.Tags)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var tag = await _context.Tags.FindAsync(tagId) ?? throw new InvalidOperationException("Tag not found.");
            if (!book.Tags.Any(t => t.Id == tagId))
            {
                book.Tags.Add(tag);
                await _context.SaveChangesAsync();
            }
        }

        public async Task AddCollectionAsync(int bookId, int collectionId)
        {
            var book = await _context.Books
                .Include(b => b.Collections)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var collection = await _context.Collections.FindAsync(collectionId) ?? throw new InvalidOperationException("Collection not found.");
            if (!book.Collections.Any(c => c.Id == collectionId))
            {
                book.Collections.Add(collection);
                await _context.SaveChangesAsync();
            }
        }

        #endregion

        #region Update Methods

        public override async Task UpdateAsync(Book book)
        {
            var existingBook = await _context.Books
                .FirstOrDefaultAsync(b => b.Id == book.Id)
                ?? throw new InvalidOperationException("Book does not exist.");

            existingBook.Title = book.Title;
            existingBook.Subtitle = book.Subtitle;
            existingBook.Description = book.Description;
            existingBook.Publisher = book.Publisher;
            existingBook.PublicationYear = book.PublicationYear;
            existingBook.CoverImageUrl = book.CoverImageUrl;
            existingBook.Copies = book.Copies;
            existingBook.Notes = book.Notes;

            await _context.SaveChangesAsync();
        }

        public async Task UpdateAuthorsAsync(int bookId, List<int> authorIds)
        {
            var book = await _context.Books
                .Include(b => b.Authors)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book does not exist.");

            book.Authors.Clear();

            var authors = await _context.Authors
                .Where(a => authorIds.Contains(a.Id))
                .ToListAsync();

            foreach (var author in authors)
            {
                book.Authors.Add(author);
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateGenresAsync(int bookId, List<int> genreIds)
        {
            var book = await _context.Books
                .Include(b => b.Genres)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book does not exist.");

            book.Genres.Clear();

            var genres = await _context.Genres
                .Where(g => genreIds.Contains(g.Id))
                .ToListAsync();

            foreach (var genre in genres)
            {
                book.Genres.Add(genre);
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateTagsAsync(int bookId, List<int> tagIds)
        {
            var book = await _context.Books
                .Include(b => b.Tags)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book does not exist.");

            book.Tags.Clear();

            var tags = await _context.Tags
                .Where(t => tagIds.Contains(t.Id))
                .ToListAsync();

            foreach (var tag in tags)
            {
                book.Tags.Add(tag);
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateCollectionsAsync(int bookId, List<int> collectionIds)
        {
            var book = await _context.Books
                .Include(b => b.Collections)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book does not exist.");

            book.Collections.Clear();

            var collections = await _context.Collections
                .Where(c => collectionIds.Contains(c.Id))
                .ToListAsync();

            foreach (var collection in collections)
            {
                book.Collections.Add(collection);
            }

            await _context.SaveChangesAsync();
        }

        #endregion

        #region Removal Methods

        public async Task RemoveGenreAsync(int bookId, int genreId)
        {
            var book = await _context.Books
                .Include(b => b.Genres)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var genre = book.Genres.FirstOrDefault(g => g.Id == genreId);
            if (genre != null)
            {
                book.Genres.Remove(genre);
                await _context.SaveChangesAsync();
            }
        }

        public async Task RemoveTagAsync(int bookId, int tagId)
        {
            var book = await _context.Books
                .Include(b => b.Tags)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var tag = book.Tags.FirstOrDefault(t => t.Id == tagId);
            if (tag != null)
            {
                book.Tags.Remove(tag);
                await _context.SaveChangesAsync();
            }
        }

        public async Task RemoveCollectionAsync(int bookId, int collectionId)
        {
            var book = await _context.Books
                .Include(b => b.Collections)
                .FirstOrDefaultAsync(b => b.Id == bookId)
                ?? throw new InvalidOperationException("Book not found.");

            var collection = book.Collections.FirstOrDefault(c => c.Id == collectionId);
            if (collection != null)
            {
                book.Collections.Remove(collection);
                await _context.SaveChangesAsync();
            }
        }

        #endregion

        #region Delete Methods

        public override async Task DeleteAsync(int bookId)
        {
            try
            {
                var book = await GetByIdAsync(bookId);
                if (book == null)
                {
                    _logger.Warning("Attempted to delete non-existent book ID: {BookId}", bookId);
                    throw new InvalidOperationException("Book does not exist.");
                }

                var hasActiveLoans = await _context.Loans
                    .AnyAsync(l => l.BookId == bookId && l.ReturnDate == null);

                if (hasActiveLoans)
                {
                    _logger.Warning("Cannot delete book {BookId} '{Title}' - has active loans",
                        bookId, book.Title);
                    throw new InvalidOperationException(
                        $"Cannot delete book '{book.Title}' because it is currently on loan.");
                }

                await base.DeleteAsync(book);
                _logger.Information("Book deleted: {Title} (ID: {BookId})", book.Title, bookId);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to delete book ID: {BookId}", bookId);
                throw;
            }
        }

        #endregion

        #region Availability Methods

        public async Task<BookAvailability> GetAvailabilityAsync(int bookId)
        {
            var book = await _context.Books
                .Include(b => b.Copies)
                    .ThenInclude(bc => bc.Loans.Where(l => l.ReturnDate == null))
                        .ThenInclude(l => l.Borrower)
                .FirstOrDefaultAsync(b => b.Id == bookId);

            if (book == null)
                return new BookAvailability { BookExists = false };

            var copyStatuses = book.Copies.Select(copy =>
            {
                var currentLoan = copy.Loans.FirstOrDefault(l => l.ReturnDate == null);
                return new BookCopyStatus
                {
                    CopyId = copy.Id,
                    CopyNumber = copy.CopyNumber,
                    IsAvailable = copy.IsAvailable,
                    BorrowerName = currentLoan?.Borrower?.Name,
                    DueDate = currentLoan?.DueDate
                };
            }).ToList();

            return new BookAvailability
            {
                BookExists = true,
                TotalCopies = book.Copies.Count,
                AvailableCopies = book.Copies.Count(c => c.IsAvailable),
                CopyStatuses = copyStatuses
            };
        }

        public async Task<int> GetAvailableCopiesAsync(int bookId)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book == null)
                return 0;

            var activeLoans = await _context.Loans
                .CountAsync(l => l.BookId == bookId && l.ReturnDate == null);

            return book.Copies.Count - activeLoans;
        }

        public async Task<bool> IsAvailableAsync(int bookId)
        {
            var availableCopies = await GetAvailableCopiesAsync(bookId);
            return availableCopies > 0;
        }

        #endregion

        #region Helper Methods

        private static IQueryable<Book> BuildQuery(IQueryable<Book> query, BookIncludeOptions options)
        {
            if (options.IncludeAuthors)
                query = query.Include(b => b.Authors);

            if (options.IncludeGenres)
                query = query.Include(b => b.Genres);

            if (options.IncludeTags)
                query = query.Include(b => b.Tags);

            if (options.IncludeCollections)
                query = query.Include(b => b.Collections);

            if (options.IncludeCopies)
                query = query.Include(b => b.Copies);

            if (options.IncludeLoans)
            {
                query = query.Include(b => b.Loans)
                        .ThenInclude(l => l.Renewals);

                if (options.IncludeBorrowers)
                {
                    query = query.Include(b => b.Loans)
                                .ThenInclude(l => l.Borrower);
                }
            }

            return query;
        }

        #endregion
    }
}